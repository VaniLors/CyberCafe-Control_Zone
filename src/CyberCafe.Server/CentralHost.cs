using System.Text.Json;
using CyberCafe.Contracts;
using CyberCafe.Data;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace CyberCafe.Server;

/// <summary>
/// Host web embebido dentro de la aplicación de escritorio.
/// Levanta SignalR en 0.0.0.0:puerto para que se conecten los agentes de la LAN.
/// </summary>
public sealed class CentralHost : IAsyncDisposable
{
    private WebApplication? _app;

    public CentralService Service { get; private set; } = null!;
    public AgentRegistry Agents { get; private set; } = null!;
    public ScreenMonitorService ScreenMonitor { get; private set; } = null!;
    public int Port { get; private set; } = AgentDefaults.DefaultPort;
    public string DatabasePath => AppPaths.DatabasePath;

    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(AppPaths.DataDirectory);

        var connectionString = $"Data Source={AppPaths.DatabasePath}";
        var options = new DbContextOptionsBuilder<CafeDbContext>()
            .UseSqlite(connectionString)
            .Options;

        await using (var db = new CafeDbContext(options))
        {
            await DatabaseInitializer.InitializeAsync(db, cancellationToken);
        }

        Port = await ReadPortAsync(options, cancellationToken);

        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ApplicationName = "CyberCafe.Server",
            EnvironmentName = Environments.Production,
        });

        builder.WebHost.UseUrls($"http://0.0.0.0:{Port}");

        builder.Logging.ClearProviders();
        builder.Logging.AddSimpleConsole(options =>
        {
            options.SingleLine = true;
            options.TimestampFormat = "HH:mm:ss ";
        });
        builder.Logging.AddProvider(new FileLoggerProvider(AppPaths.LogsDirectory));

        builder.Services.AddDbContextFactory<CafeDbContext>(dbOptions =>
            dbOptions.UseSqlite(connectionString));

        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton<AgentRegistry>();
        builder.Services.AddSingleton<ScreenMonitorService>();
        builder.Services.AddSingleton(new ProductImageStore());
        builder.Services.AddSingleton(new SoundFileStore());
        builder.Services.AddSingleton<CentralService>();
        builder.Services.AddHostedService<SessionExpiryWorker>();

        builder.Services
            .AddSignalR()
            .AddJsonProtocol(protocol =>
            {
                protocol.PayloadSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
                protocol.PayloadSerializerOptions.PropertyNameCaseInsensitive = true;
            });

        var app = builder.Build();

        app.MapGet("/", () => Results.Text(
            "CyberCafe Central activo. Este puerto es para los agentes de las PCs."));

        app.MapGet("/health", () => Results.Ok(new
        {
            status = "ok",
            server = Environment.MachineName,
            time = DateTimeOffset.UtcNow,
            port = Port,
        }));

        // El logo se sirve por HTTP (no por SignalR) para no enviar imágenes
        // dentro de los mensajes de orden y poder cachearlo en cada agente.
        app.MapGet(AgentRoutes.Logo, async Task<IResult> (
            IDbContextFactory<CafeDbContext> dbFactory,
            ProductImageStore images,
            HttpContext http,
            CancellationToken cancellationToken) =>
        {
            await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
            var source = await db.Settings
                .Where(x => x.Key == SettingKeys.LogoImage)
                .Select(x => x.Value)
                .FirstOrDefaultAsync(cancellationToken);

            if (string.IsNullOrWhiteSpace(source))
            {
                return Results.NotFound();
            }

            var path = images.ResolveManagedPath(source);
            if (!File.Exists(path))
            {
                return Results.NotFound();
            }

            http.Response.Headers.CacheControl = "public, max-age=60";
            http.Response.Headers.ETag = $"\"{Path.GetFileName(path)}\"";
            return Results.File(path, ContentTypeOf(path));
        });

        // Fotogramas del monitoreo. Van por HTTP porque una imagen en SignalR
        // sería demasiado pesada; la clave de agente evita que otro equipo inyecte pantallas.
        app.MapPost(AgentRoutes.ScreenFrame, async Task<IResult> (
            AgentScreenFrameUpload frame,
            CentralService central,
            AgentRegistry agents,
            HttpContext http,
            CancellationToken cancellationToken) =>
        {
            if (http.Request.ContentLength is > 4 * 1024 * 1024)
            {
                return Results.StatusCode(413);
            }

            if (string.IsNullOrWhiteSpace(frame.ResourceCode) || frame.Png is not { Length: > 0 })
            {
                return Results.BadRequest();
            }

            if (!await central.VerifyAgentKeyAsync(frame.AgentKey, cancellationToken))
            {
                return Results.Unauthorized();
            }

            var connection = agents.GetByCode(frame.ResourceCode);
            if (connection is null)
            {
                return Results.Forbid();
            }

            await central.RecordScreenFrameAsync(frame, connection.ResourceId, cancellationToken);
            return Results.Ok();
        });

        app.MapHub<AgentHub>(AgentHubMethods.Route);

        await app.StartAsync(cancellationToken);

        _app = app;
        Service = app.Services.GetRequiredService<CentralService>();
        Agents = app.Services.GetRequiredService<AgentRegistry>();
        ScreenMonitor = app.Services.GetRequiredService<ScreenMonitorService>();
    }

    private static string ContentTypeOf(string path)
        => Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".gif" => "image/gif",
            ".bmp" => "image/bmp",
            ".webp" => "image/webp",
            _ => "application/octet-stream",
        };

    private static async Task<int> ReadPortAsync(
        DbContextOptions<CafeDbContext> options,
        CancellationToken cancellationToken)
    {
        await using var db = new CafeDbContext(options);
        var value = await db.Settings
            .Where(x => x.Key == SettingKeys.Port)
            .Select(x => x.Value)
            .FirstOrDefaultAsync(cancellationToken);

        if (int.TryParse(value, out var port) && port is >= 1024 and <= 65535)
        {
            return port;
        }

        return AgentDefaults.DefaultPort;
    }

    public async ValueTask DisposeAsync()
    {
        if (_app is null)
        {
            return;
        }

        try
        {
            await _app.StopAsync(TimeSpan.FromSeconds(5));
        }
        catch
        {
            // Cierre forzado.
        }

        await _app.DisposeAsync();
        _app = null;
    }
}

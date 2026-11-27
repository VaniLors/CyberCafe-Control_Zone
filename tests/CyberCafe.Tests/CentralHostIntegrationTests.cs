using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using CyberCafe.Contracts;
using CyberCafe.Data;
using CyberCafe.Domain;
using CyberCafe.Server;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;

namespace CyberCafe.Tests;

/// <summary>
/// Prueba de humo de extremo a extremo: levanta el host real (Kestrel + SignalR),
/// conecta un cliente con el mismo protocolo que usa CyberCafe.Agent y comprueba
/// registro, heartbeat, órdenes y desconexión sobre HTTP real.
/// </summary>
[Collection("CentralHost")]
public class CentralHostIntegrationTests
{
    [Fact]
    public async Task El_agente_real_se_registra_recibe_ordenes_y_se_desconecta()
    {
        var previousDataDir = Environment.GetEnvironmentVariable("CYBERCAFE_DATA_DIR");
        var dataDir = Path.Combine(
            Path.GetTempPath(),
            "cybercafe-integration-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dataDir);
        Environment.SetEnvironmentVariable("CYBERCAFE_DATA_DIR", dataDir);

        try
        {
            var port = GetFreePort();
            var connectionString = $"Data Source={Path.Combine(dataDir, "cybercafe.db")}";
            var options = new DbContextOptionsBuilder<CafeDbContext>()
                .UseSqlite(connectionString)
                .Options;

            await using (var db = new CafeDbContext(options))
            {
                await DatabaseInitializer.InitializeAsync(db, seedDefaultAssets: false);

                var portSetting = await db.Settings.FirstAsync(x => x.Key == SettingKeys.Port);
                portSetting.Value = port.ToString();
                await db.SaveChangesAsync();
            }

            await using var host = new CentralHost();
            await host.StartAsync();
            Assert.Equal(port, host.Port);

            string agentKey;
            await using (var db = new CafeDbContext(options))
            {
                agentKey = await db.Settings
                    .Where(x => x.Key == SettingKeys.AgentKey)
                    .Select(x => x.Value)
                    .FirstAsync();
            }

            var commands = new ConcurrentQueue<AgentCommand>();

            await using var connection = new HubConnectionBuilder()
                .WithUrl($"http://127.0.0.1:{port}{AgentHubMethods.Route}")
                .Build();

            connection.On<AgentCommand>(
                AgentHubMethods.ReceiveCommand,
                command => commands.Enqueue(command));

            await connection.StartAsync();

            var rejected = await connection.InvokeAsync<AgentRegistrationResult>(
                AgentHubMethods.Register,
                new AgentRegistration("PC-01", "clave-mala", "TEST-PC", null, "1.0.0", "Linux"));
            Assert.False(rejected.Success);

            var registration = await connection.InvokeAsync<AgentRegistrationResult>(
                AgentHubMethods.Register,
                new AgentRegistration("PC-01", agentKey, "TEST-PC", "127.0.0.1", "1.0.0", "Linux"));

            Assert.True(registration.Success, registration.Message);
            Assert.Equal(AgentRuntimeState.Locked, registration.State);
            Assert.True(host.Agents.IsOnline(registration.ResourceId!.Value));

            await WaitUntilAsync(
                () => commands.Any(x => x.Type == AgentCommandType.Lock),
                "El agente no recibió la orden inicial de bloqueo.");

            await connection.InvokeAsync(
                AgentHubMethods.Heartbeat,
                new AgentHeartbeat(
                    "PC-01",
                    AgentRuntimeState.Locked,
                    null,
                    null,
                    DateTimeOffset.UtcNow));

            var online = host.Agents.Get(registration.ResourceId!.Value);
            Assert.NotNull(online);
            Assert.Equal("TEST-PC", online!.MachineName);

            var luis = await GetEmployeeIdAsync(options, "Luis");
            var login = await host.Service.LoginAsync(luis, DatabaseInitializer.DefaultStaffPassword);
            Assert.True(login.Success, login.Message);
            var shift = await host.Service.OpenShiftAsync(new OpenShiftRequest(luis, 50m));
            Assert.True(shift.Success, shift.Message);

            var started = await host.Service.StartSessionAsync(
                new StartSessionRequest(
                    registration.ResourceId!.Value,
                    SessionMode.Prepaid,
                    60,
                    PaymentMethod.Cash),
                luis);

            Assert.True(started.Success, started.Message);

            await WaitUntilAsync(
                () => commands.Any(x =>
                    x.Type == AgentCommandType.StartSession &&
                    x.SessionId == started.Id),
                "El agente no recibió la orden de iniciar sesión.");

            var verified = await connection.InvokeAsync<OperationResult>(
                AgentHubMethods.VerifyOwnerPassword,
                new OwnerPasswordCheck(DatabaseInitializer.DefaultOwnerPassword));
            Assert.True(verified.Success, verified.Message);

            var maintenance = await connection.InvokeAsync<MaintenanceUnlockResponse>(
                AgentHubMethods.RequestMaintenanceUnlock,
                new MaintenanceUnlockRequest("PC-01", DatabaseInitializer.DefaultOwnerPassword));
            Assert.False(maintenance.Success); // Hay una sesión activa en ese equipo.

            // El personal de turno también puede suspender la PC (antes solo el dueño).
            var suspended = await host.Service.SuspendAgentAsync(
                registration.ResourceId!.Value,
                luis);
            Assert.True(suspended.Success, suspended.Message);

            await WaitUntilAsync(
                () => commands.Any(x => x.Type == AgentCommandType.Suspend),
                "El agente no recibió la orden de suspensión.");

            await connection.StopAsync();

            await WaitUntilAsync(
                () => !host.Agents.IsOnline(registration.ResourceId!.Value),
                "La central no marcó al agente como desconectado.");
        }
        finally
        {
            Environment.SetEnvironmentVariable("CYBERCAFE_DATA_DIR", previousDataDir);

            try
            {
                Directory.Delete(dataDir, recursive: true);
            }
            catch
            {
                // La carpeta temporal puede quedar bloqueada en Windows; no afecta la prueba.
            }
        }
    }

    [Fact]
    public async Task El_logo_configurado_por_el_dueno_se_entrega_a_los_agentes()
    {
        var previousDataDir = Environment.GetEnvironmentVariable("CYBERCAFE_DATA_DIR");
        var dataDir = Path.Combine(
            Path.GetTempPath(),
            "cybercafe-logo-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dataDir);
        Environment.SetEnvironmentVariable("CYBERCAFE_DATA_DIR", dataDir);

        try
        {
            var port = GetFreePort();
            var connectionString = $"Data Source={Path.Combine(dataDir, "cybercafe.db")}";
            var options = new DbContextOptionsBuilder<CafeDbContext>()
                .UseSqlite(connectionString)
                .Options;

            await using (var db = new CafeDbContext(options))
            {
                await DatabaseInitializer.InitializeAsync(db, seedDefaultAssets: false);
                var portSetting = await db.Settings.FirstAsync(x => x.Key == SettingKeys.Port);
                portSetting.Value = port.ToString();
                await db.SaveChangesAsync();
            }

            var png = Convert.FromBase64String(
                "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8DwHwAFAAH/q842iQAAAABJRU5ErkJggg==");
            var imagesDir = Path.Combine(dataDir, "images", "products");
            Directory.CreateDirectory(imagesDir);
            var logoPath = Path.Combine(imagesDir, "logo-prueba.png");
            await File.WriteAllBytesAsync(logoPath, png);

            await using (var db = new CafeDbContext(options))
            {
                var setting = await db.Settings.FirstAsync(x => x.Key == SettingKeys.LogoImage);
                setting.Value = $"images/products/{Path.GetFileName(logoPath)}";
                await db.SaveChangesAsync();
            }

            await using var host = new CentralHost();
            await host.StartAsync();

            using var http = new HttpClient
            {
                BaseAddress = new Uri($"http://127.0.0.1:{port}"),
            };

            var response = await http.GetAsync(AgentRoutes.Logo);
            response.EnsureSuccessStatusCode();
            Assert.Equal("image/png", response.Content.Headers.ContentType?.MediaType);
            Assert.NotNull(response.Headers.ETag);
            Assert.Equal(png, await response.Content.ReadAsByteArrayAsync());

            await using (var db = new CafeDbContext(options))
            {
                var setting = await db.Settings.FirstAsync(x => x.Key == SettingKeys.LogoImage);
                setting.Value = string.Empty;
                await db.SaveChangesAsync();
            }

            var withoutLogo = await http.GetAsync(AgentRoutes.Logo);
            Assert.Equal(HttpStatusCode.NotFound, withoutLogo.StatusCode);
        }
        finally
        {
            Environment.SetEnvironmentVariable("CYBERCAFE_DATA_DIR", previousDataDir);

            try
            {
                Directory.Delete(dataDir, recursive: true);
            }
            catch
            {
                // En Windows la carpeta puede quedar bloqueada; no afecta la prueba.
            }
        }
    }

    private static async Task<int> GetEmployeeIdAsync(
        DbContextOptions<CafeDbContext> options,
        string name)
    {
        await using var db = new CafeDbContext(options);
        return await db.Employees
            .Where(x => x.DisplayName == name)
            .Select(x => x.Id)
            .FirstAsync();
    }

    private static int GetFreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    private static async Task WaitUntilAsync(
        Func<bool> condition,
        string failureMessage,
        int timeoutMilliseconds = 10_000)
    {
        var deadline = DateTimeOffset.UtcNow.AddMilliseconds(timeoutMilliseconds);

        while (DateTimeOffset.UtcNow < deadline)
        {
            if (condition())
            {
                return;
            }

            await Task.Delay(50);
        }

        Assert.Fail(failureMessage);
    }
}

[CollectionDefinition("CentralHost", DisableParallelization = true)]
public class CentralHostCollection;

using CyberCafe.Contracts;

namespace CyberCafe.Agent.Services;

/// <summary>Logo ya descargado: ruta para caché y bytes para crear el Bitmap sin bloquear el archivo.</summary>
public sealed record AgentLogoData(string? Path, byte[]? Bytes)
{
    public static AgentLogoData None => new(null, null);
}

/// <summary>
/// Descarga el logo configurado en la central y lo guarda en la carpeta de datos
/// del agente. Así la pantalla de bloqueo sigue mostrando el logo aunque la red
/// falle justo después de haberlo descargado.
/// </summary>
public sealed class AgentLogoStore
{
    private const long MaxBytes = 8 * 1024 * 1024;

    private static readonly HttpClient Http = CreateHttpClient();

    private readonly string _directory;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private string? _etag;

    public AgentLogoStore(AgentConfigStore configStore)
    {
        _directory = Path.Combine(configStore.DataDirectory, "branding");
        LogoPath = LoadCachedLogo();
    }

    /// <summary>Archivo local del logo ya descargado, si existe.</summary>
    public string? LogoPath { get; private set; }

    /// <summary>Devuelve el logo guardado del arranque anterior, si hay uno.</summary>
    public AgentLogoData GetCached()
    {
        var path = LogoPath;
        if (path is null || !File.Exists(path))
        {
            return AgentLogoData.None;
        }

        try
        {
            return new AgentLogoData(path, File.ReadAllBytes(path));
        }
        catch
        {
            return AgentLogoData.None;
        }
    }

    /// <summary>
    /// Pide el logo a la central. Devuelve datos vacíos si no hay logo.
    /// Nunca lanza: un fallo de red no debe afectar al bloqueo de la PC.
    /// </summary>
    public async Task<AgentLogoData> RefreshAsync(
        AgentConfig config,
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            using var response = await Http.GetAsync(
                $"{config.BaseUrl}{AgentRoutes.Logo}",
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken);

            if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                Clear();
                return AgentLogoData.None;
            }

            response.EnsureSuccessStatusCode();

            var etag = response.Headers.ETag?.Tag;
            if (LogoPath is not null &&
                File.Exists(LogoPath) &&
                !string.IsNullOrWhiteSpace(etag) &&
                string.Equals(etag, _etag, StringComparison.Ordinal))
            {
                return GetCached();
            }

            var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken);
            if (bytes.Length == 0 || bytes.Length > MaxBytes)
            {
                // Se conserva el último logo bueno.
                return GetCached();
            }

            var extension = ExtensionOf(response.Content.Headers.ContentType?.MediaType, etag);
            Directory.CreateDirectory(_directory);

            var finalPath = Path.Combine(_directory, $"logo{extension}");
            var tempPath = Path.Combine(_directory, $"logo{extension}.tmp");

            await File.WriteAllBytesAsync(tempPath, bytes, cancellationToken);
            if (File.Exists(finalPath))
            {
                File.Delete(finalPath);
            }

            File.Move(tempPath, finalPath);

            foreach (var old in Directory.GetFiles(_directory, "logo.*"))
            {
                if (!string.Equals(old, finalPath, StringComparison.OrdinalIgnoreCase))
                {
                    TryDelete(old);
                }
            }

            LogoPath = finalPath;
            _etag = etag;
            return new AgentLogoData(finalPath, bytes);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Se usa cuando el dueño quita el logo o cambia de central.</summary>
    public void Clear()
    {
        _etag = null;
        var path = LogoPath;
        LogoPath = null;

        if (path is null)
        {
            return;
        }

        TryDelete(path);
    }

    private string? LoadCachedLogo()
    {
        try
        {
            if (!Directory.Exists(_directory))
            {
                return null;
            }

            return Directory
                .GetFiles(_directory, "logo.*")
                .Where(x => !x.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .FirstOrDefault();
        }
        catch
        {
            return null;
        }
    }

    private static string ExtensionOf(string? mediaType, string? etag)
        => mediaType?.ToLowerInvariant() switch
        {
            "image/png" => ".png",
            "image/jpeg" => ".jpg",
            "image/gif" => ".gif",
            "image/bmp" => ".bmp",
            "image/webp" => ".webp",
            _ => ExtensionOfTag(etag),
        };

    private static string ExtensionOfTag(string? etag)
    {
        var tag = etag?.Trim('"') ?? string.Empty;
        var extension = Path.GetExtension(tag);
        return extension.Length is >= 4 and <= 5 ? extension.ToLowerInvariant() : ".png";
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            // Un archivo bloqueado no debe tumbar el agente.
        }
    }

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(8),
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("CyberCafeAgent/1.0");
        return client;
    }
}

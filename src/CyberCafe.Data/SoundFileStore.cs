namespace CyberCafe.Data;

public sealed record SoundFileResult(
    bool Success,
    string? SoundSource,
    string Message)
{
    public static SoundFileResult Ok(string? soundSource)
        => new(true, soundSource, "Sonido listo.");

    public static SoundFileResult Fail(string message)
        => new(false, null, message);
}

/// <summary>
/// Guarda una copia administrada del audio de la alarma dentro de la carpeta de datos.
/// Igual que las imágenes, esto evita que la alarma deje de sonar si el archivo
/// original se mueve o se elimina.
/// </summary>
public sealed class SoundFileStore
{
    public const long MaxBytes = 20 * 1024 * 1024;

    public const string RelativeFolder = "sounds";

    private static readonly string[] AllowedExtensions =
    [
        ".wav", ".mp3",
    ];

    private readonly string _baseDirectory;

    public SoundFileStore(string? baseDirectory = null)
    {
        _baseDirectory = baseDirectory ?? AppPaths.DataDirectory;
    }

    public string SoundsDirectory => Path.Combine(_baseDirectory, "sounds");

    public async Task<SoundFileResult> NormalizeAsync(
        string? source,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(source))
        {
            return SoundFileResult.Ok(null);
        }

        var value = source.Trim();

        if (IsManagedRelative(value))
        {
            return ManagedFileExists(value);
        }

        if (value.StartsWith("file://", StringComparison.OrdinalIgnoreCase) &&
            Uri.TryCreate(value, UriKind.Absolute, out var fileUri))
        {
            value = fileUri.LocalPath;
        }

        // Si ya es un archivo dentro de la carpeta administrada no lo copiamos de nuevo.
        if (IsInsideSoundsDirectory(value))
        {
            return SoundFileResult.Ok(ToRelative(value));
        }

        return await CopyLocalAsync(value, cancellationToken);
    }

    public string ResolveManagedPath(string? soundSource)
    {
        if (string.IsNullOrWhiteSpace(soundSource))
        {
            return string.Empty;
        }

        // Solo usamos el nombre del archivo para evitar rutas con "..".
        var fileName = Path.GetFileName(soundSource.Replace('\\', '/'));
        return Path.Combine(SoundsDirectory, fileName);
    }

    public void DeleteManaged(string? soundSource)
    {
        if (string.IsNullOrWhiteSpace(soundSource))
        {
            return;
        }

        try
        {
            if (IsManagedRelative(soundSource) || IsInsideSoundsDirectory(soundSource))
            {
                var path = ResolveManagedPath(soundSource);
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
        }
        catch
        {
            // Limpieza best-effort: un audio huérfano no debe romper el guardado.
        }
    }

    private SoundFileResult ManagedFileExists(string relative)
    {
        var path = ResolveManagedPath(relative);
        return File.Exists(path)
            ? SoundFileResult.Ok(ToRelative(path))
            : SoundFileResult.Fail(
                "El audio guardado ya no existe. Elige otro archivo y vuelve a guardar.");
    }

    private async Task<SoundFileResult> CopyLocalAsync(
        string path,
        CancellationToken cancellationToken)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists)
            {
                return SoundFileResult.Fail(
                    "No se encontró el archivo de audio. Revisa la ruta o elige el archivo nuevamente.");
            }

            if (info.Length <= 0)
            {
                return SoundFileResult.Fail("El archivo de audio está vacío.");
            }

            if (info.Length > MaxBytes)
            {
                return SoundFileResult.Fail("El audio supera el límite de 20 MB.");
            }

            var extension = Path.GetExtension(path).ToLowerInvariant();
            if (!AllowedExtensions.Contains(extension))
            {
                return SoundFileResult.Fail(
                    "El archivo no es un audio compatible. Usa WAV o MP3.");
            }

            if (extension == ".wav" && !LooksLikeWave(path))
            {
                return SoundFileResult.Fail(
                    "El archivo WAV no es válido. Elige un WAV real, no otro archivo renombrado.");
            }

            if (extension == ".mp3" && !LooksLikeMp3(path))
            {
                return SoundFileResult.Fail(
                    "El archivo MP3 no es válido. Elige un MP3 real, no otro archivo renombrado.");
            }

            Directory.CreateDirectory(SoundsDirectory);
            var destination = Path.Combine(SoundsDirectory, $"{Guid.NewGuid():N}{extension}");

            await using (var input = new FileStream(
                             path, FileMode.Open, FileAccess.Read, FileShare.Read,
                             81920, useAsync: true))
            await using (var output = new FileStream(
                             destination, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                             81920, useAsync: true))
            {
                await input.CopyToAsync(output, cancellationToken);
            }

            return SoundFileResult.Ok(ToRelative(destination));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return SoundFileResult.Fail($"No se pudo copiar el audio: {ex.Message}");
        }
    }

    private bool IsInsideSoundsDirectory(string path)
    {
        try
        {
            if (!Path.IsPathRooted(path))
            {
                return false;
            }

            var fullPath = Path.GetFullPath(path);
            var directory = Path.GetFullPath(SoundsDirectory)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;

            return fullPath.StartsWith(directory, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    private static bool LooksLikeWave(string path)
    {
        try
        {
            Span<byte> header = stackalloc byte[12];
            using var stream = new FileStream(
                path, FileMode.Open, FileAccess.Read, FileShare.Read, 16, useAsync: false);

            if (stream.Read(header) < header.Length || stream.Length <= 44)
            {
                return false;
            }

            return header[..4].SequenceEqual("RIFF"u8)
                   && header[8..12].SequenceEqual("WAVE"u8);
        }
        catch
        {
            return false;
        }
    }

    private static bool LooksLikeMp3(string path)
    {
        try
        {
            Span<byte> header = stackalloc byte[3];
            using var stream = new FileStream(
                path, FileMode.Open, FileAccess.Read, FileShare.Read, 8, useAsync: false);

            if (stream.Read(header) < header.Length)
            {
                return false;
            }

            return (header[0] == (byte)'I' && header[1] == (byte)'D' && header[2] == (byte)'3')
                   || (header[0] == 0xFF && (header[1] & 0xE0) == 0xE0);
        }
        catch
        {
            return false;
        }
    }

    private static bool IsManagedRelative(string value)
        => value
            .Replace('\\', '/')
            .StartsWith($"{RelativeFolder}/", StringComparison.OrdinalIgnoreCase);

    private static string ToRelative(string path)
        => $"{RelativeFolder}/{Path.GetFileName(path)}";
}

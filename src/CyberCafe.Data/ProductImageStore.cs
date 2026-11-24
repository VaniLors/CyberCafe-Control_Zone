namespace CyberCafe.Data;

public sealed record ProductImageResult(
    bool Success,
    string? ImageSource,
    string Message)
{
    public static ProductImageResult Ok(string? imageSource)
        => new(true, imageSource, "Imagen lista.");

    public static ProductImageResult Fail(string message)
        => new(false, null, message);
}

/// <summary>
/// Normaliza las imágenes de los productos. Acepta una URL (http/https) o un archivo
/// local y siempre deja una copia administrada dentro de la carpeta de datos.
/// Guardar una copia local permite que el catálogo siga mostrando las imágenes
/// aunque se corte internet o el archivo original se mueva.
/// </summary>
public sealed class ProductImageStore
{
    public const long MaxBytes = 8 * 1024 * 1024;

    public const string RelativeFolder = "images/products";

    private static readonly HttpClient Http = CreateHttpClient();

    private readonly string _baseDirectory;

    public ProductImageStore(string? baseDirectory = null)
    {
        _baseDirectory = baseDirectory ?? AppPaths.DataDirectory;
    }

    public string ImagesDirectory
        => Path.Combine(_baseDirectory, "images", "products");

    public async Task<ProductImageResult> NormalizeAsync(
        string? source,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(source))
        {
            return ProductImageResult.Ok(null);
        }

        var value = source.Trim();

        if (IsManagedRelative(value))
        {
            return ManagedFileExists(value);
        }

        if (Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
            (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
        {
            return await DownloadAsync(uri, cancellationToken);
        }

        if (value.StartsWith("file://", StringComparison.OrdinalIgnoreCase) &&
            Uri.TryCreate(value, UriKind.Absolute, out var fileUri))
        {
            value = fileUri.LocalPath;
        }

        // Si ya es un archivo dentro de la carpeta administrada no lo copiamos de nuevo.
        if (IsInsideImagesDirectory(value))
        {
            return ProductImageResult.Ok(ToRelative(value));
        }

        return await CopyLocalAsync(value, cancellationToken);
    }

    public string ResolveManagedPath(string imageSource)
    {
        // Solo usamos el nombre del archivo para evitar rutas con "..".
        var fileName = Path.GetFileName(imageSource.Replace('\\', '/'));
        return Path.Combine(ImagesDirectory, fileName);
    }

    public void DeleteManaged(string? imageSource)
    {
        if (string.IsNullOrWhiteSpace(imageSource))
        {
            return;
        }

        try
        {
            if (IsManagedRelative(imageSource) || IsInsideImagesDirectory(imageSource))
            {
                var path = ResolveManagedPath(imageSource);
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
        }
        catch
        {
            // Limpieza best-effort: una imagen huérfana no debe romper el guardado.
        }
    }

    private ProductImageResult ManagedFileExists(string relative)
    {
        var path = ResolveManagedPath(relative);
        return File.Exists(path)
            ? ProductImageResult.Ok(ToRelative(path))
            : ProductImageResult.Fail(
                "La imagen guardada ya no existe. Elige otra imagen y vuelve a guardar.");
    }

    private async Task<ProductImageResult> CopyLocalAsync(
        string path,
        CancellationToken cancellationToken)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists)
            {
                return ProductImageResult.Fail(
                    "No se encontró el archivo de imagen. Revisa la ruta o elige el archivo nuevamente.");
            }

            if (info.Length <= 0)
            {
                return ProductImageResult.Fail("El archivo de imagen está vacío.");
            }

            if (info.Length > MaxBytes)
            {
                return ProductImageResult.Fail("La imagen supera el límite de 8 MB.");
            }

            var header = await ReadHeaderAsync(path, cancellationToken);
            var extension = DetectImageExtension(header);
            if (extension is null)
            {
                return ProductImageResult.Fail(
                    "El archivo no es una imagen compatible. Usa PNG, JPG, WEBP, BMP o GIF.");
            }

            Directory.CreateDirectory(ImagesDirectory);
            var destination = Path.Combine(ImagesDirectory, $"{Guid.NewGuid():N}{extension}");

            await using (var input = new FileStream(
                             path, FileMode.Open, FileAccess.Read, FileShare.Read,
                             81920, useAsync: true))
            await using (var output = new FileStream(
                             destination, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                             81920, useAsync: true))
            {
                await input.CopyToAsync(output, cancellationToken);
            }

            return ProductImageResult.Ok(ToRelative(destination));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return ProductImageResult.Fail($"No se pudo copiar la imagen: {ex.Message}");
        }
    }

    private async Task<ProductImageResult> DownloadAsync(
        Uri uri,
        CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(ImagesDirectory);
        var temp = Path.Combine(ImagesDirectory, $"{Guid.NewGuid():N}.tmp");

        try
        {
            using var response = await Http.GetAsync(
                uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            response.EnsureSuccessStatusCode();

            if (response.Content.Headers.ContentLength is > MaxBytes)
            {
                return ProductImageResult.Fail("La imagen supera el límite de 8 MB.");
            }

            await using (var input = await response.Content.ReadAsStreamAsync(cancellationToken))
            await using (var output = new FileStream(
                             temp, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                             81920, useAsync: true))
            {
                var buffer = new byte[81920];
                long total = 0;
                int read;
                while ((read = await input.ReadAsync(buffer, cancellationToken)) > 0)
                {
                    total += read;
                    if (total > MaxBytes)
                    {
                        return ProductImageResult.Fail("La imagen supera el límite de 8 MB.");
                    }

                    await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                }

                if (total == 0)
                {
                    return ProductImageResult.Fail("La URL no devolvió ninguna imagen.");
                }
            }

            var header = await ReadHeaderAsync(temp, cancellationToken);
            var extension = DetectImageExtension(header);
            if (extension is null)
            {
                return ProductImageResult.Fail(
                    "La URL no devolvió una imagen compatible. Usa PNG, JPG, WEBP, BMP o GIF.");
            }

            var destination = Path.Combine(ImagesDirectory, $"{Guid.NewGuid():N}{extension}");
            File.Move(temp, destination);
            return ProductImageResult.Ok(ToRelative(destination));
        }
        catch (HttpRequestException ex)
        {
            return ProductImageResult.Fail($"No se pudo descargar la imagen: {ex.Message}");
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return ProductImageResult.Fail("La descarga de la imagen tardó demasiado. Intenta otra vez.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return ProductImageResult.Fail($"No se pudo guardar la imagen: {ex.Message}");
        }
        finally
        {
            try
            {
                if (File.Exists(temp))
                {
                    File.Delete(temp);
                }
            }
            catch
            {
                // Sin acción: el archivo temporal se limpia en el próximo intento.
            }
        }
    }

    private bool IsInsideImagesDirectory(string path)
    {
        try
        {
            if (!Path.IsPathRooted(path))
            {
                return false;
            }

            var fullPath = Path.GetFullPath(path);
            var directory = Path.GetFullPath(ImagesDirectory)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;

            return fullPath.StartsWith(directory, StringComparison.OrdinalIgnoreCase);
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

    private static async Task<byte[]> ReadHeaderAsync(
        string path,
        CancellationToken cancellationToken)
    {
        var header = new byte[16];
        await using var stream = new FileStream(
            path, FileMode.Open, FileAccess.Read, FileShare.Read,
            4096, useAsync: true);
        var read = await stream.ReadAsync(header.AsMemory(), cancellationToken);
        return header[..read];
    }

    private static string? DetectImageExtension(ReadOnlySpan<byte> header)
    {
        if (header.Length >= 8 &&
            header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4E && header[3] == 0x47 &&
            header[4] == 0x0D && header[5] == 0x0A && header[6] == 0x1A && header[7] == 0x0A)
        {
            return ".png";
        }

        if (header.Length >= 3 &&
            header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF)
        {
            return ".jpg";
        }

        if (header.Length >= 6 &&
            header[0] == 0x47 && header[1] == 0x49 && header[2] == 0x46 && header[3] == 0x38)
        {
            return ".gif";
        }

        if (header.Length >= 2 && header[0] == 0x42 && header[1] == 0x4D)
        {
            return ".bmp";
        }

        if (header.Length >= 12 &&
            header[0] == 0x52 && header[1] == 0x49 && header[2] == 0x46 && header[3] == 0x46 &&
            header[8] == 0x57 && header[9] == 0x45 && header[10] == 0x42 && header[11] == 0x50)
        {
            return ".webp";
        }

        return null;
    }

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(20),
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("CyberCafe/1.0");
        return client;
    }
}

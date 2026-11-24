using Avalonia.Media.Imaging;
using CyberCafe.Data;

namespace CyberCafe.Desktop.Services;

/// <summary>
/// Carga las imágenes administradas de los productos como Bitmap y las mantiene
/// en memoria. Las imágenes se guardan con un nombre único, por lo que no hace
/// falta invalidar la caché cuando el dueño cambia una foto.
/// </summary>
public static class ProductImageCache
{
    private static readonly Dictionary<string, Bitmap> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly object Gate = new();

    public static Bitmap? Load(string? source)
    {
        if (string.IsNullOrWhiteSpace(source))
        {
            return null;
        }

        lock (Gate)
        {
            if (Cache.TryGetValue(source, out var cached))
            {
                return cached;
            }

            var path = ResolvePath(source);
            if (path is null || !File.Exists(path))
            {
                return null;
            }

            try
            {
                var bitmap = new Bitmap(path);
                Cache[source] = bitmap;
                return bitmap;
            }
            catch
            {
                // Un archivo dañado no debe romper el catálogo.
                return null;
            }
        }
    }

    private static string? ResolvePath(string source)
    {
        var normalized = source.Replace('\\', '/');

        if (normalized.StartsWith(
                $"{ProductImageStore.RelativeFolder}/",
                StringComparison.OrdinalIgnoreCase))
        {
            var fileName = Path.GetFileName(normalized);
            return Path.Combine(AppPaths.ProductImagesDirectory, fileName);
        }

        return Path.IsPathRooted(source) ? source : null;
    }
}

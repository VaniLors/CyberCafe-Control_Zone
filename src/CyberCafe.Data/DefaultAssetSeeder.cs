using CyberCafe.Domain;
using Microsoft.EntityFrameworkCore;

namespace CyberCafe.Data;

/// <summary>
/// Deja listos los recursos que vienen dentro del instalador. El logo Zona Gamer
/// se fuerza siempre en todas las instalaciones para que nunca aparezca el
/// monograma CC. El QR y la canción se copian solo la primera vez, para no
/// sobrescribir lo que el dueño cambie o quita después.
/// </summary>
public static class DefaultAssetSeeder
{
    private const string AlarmResource =
        "CyberCafe.Data.Assets.alarma-bitter-sweet-symphony.mp3";
    private const string QrResource =
        "CyberCafe.Data.Assets.qr-banco-fie.png";
    private const string LogoResource =
        "CyberCafe.Data.Assets.logo-zona-gamer.png";

    public static async Task SeedAsync(
        CafeDbContext db,
        ProductImageStore? images = null,
        SoundFileStore? sounds = null,
        CancellationToken cancellationToken = default)
    {
        var alreadySeeded = await db.Settings
            .Where(x => x.Key == SettingKeys.DefaultAssetsSeeded)
            .Select(x => x.Value)
            .FirstOrDefaultAsync(cancellationToken);
        var firstRun = !string.Equals(alreadySeeded, "1", StringComparison.Ordinal);

        images ??= new ProductImageStore();
        sounds ??= new SoundFileStore();

        var changed = false;

        if (firstRun)
        {
            changed |= await EnsureAssetAsync(
                db,
                SettingKeys.AlarmSoundFile,
                AlarmResource,
                "alarma-bitter-sweet-symphony.mp3",
                sounds.SoundsDirectory,
                SoundFileStore.RelativeFolder,
                cancellationToken);

            changed |= await EnsureAssetAsync(
                db,
                SettingKeys.QrPaymentImage,
                QrResource,
                "qr-banco-fie.png",
                images.ImagesDirectory,
                ProductImageStore.RelativeFolder,
                cancellationToken);
        }

        // El logo no es configurable: se repone en cada arranque aunque una
        // instalación anterior tuviera otra imagen o ninguna.
        changed |= await EnsureDefaultLogoAsync(
            db,
            images,
            LogoResource,
            "logo-zona-gamer.png",
            images.ImagesDirectory,
            ProductImageStore.RelativeFolder,
            cancellationToken);

        if (firstRun || changed)
        {
            var marker = await db.Settings
                .FirstOrDefaultAsync(x => x.Key == SettingKeys.DefaultAssetsSeeded, cancellationToken);
            if (marker is null)
            {
                db.Settings.Add(new AppSetting { Key = SettingKeys.DefaultAssetsSeeded, Value = "1" });
            }
            else
            {
                marker.Value = "1";
            }

            await db.SaveChangesAsync(cancellationToken);
        }
    }

    private static async Task<bool> EnsureAssetAsync(
        CafeDbContext db,
        string key,
        string resourceName,
        string fileName,
        string directory,
        string relativeFolder,
        CancellationToken cancellationToken)
    {
        var setting = await db.Settings
            .FirstOrDefaultAsync(x => x.Key == key, cancellationToken);

        // Una configuración existente del dueño siempre gana.
        if (setting is not null && !string.IsNullOrWhiteSpace(setting.Value))
        {
            return false;
        }

        var bytes = await ReadEmbeddedAsync(resourceName, cancellationToken);
        if (bytes is null)
        {
            return false;
        }

        var changed = await WriteFileIfNeededAsync(
            directory, fileName, bytes, cancellationToken);

        if (setting is null)
        {
            setting = new AppSetting { Key = key };
            db.Settings.Add(setting);
        }

        setting.Value = $"{relativeFolder}/{fileName}";
        return true;
    }

    private static async Task<bool> EnsureDefaultLogoAsync(
        CafeDbContext db,
        ProductImageStore images,
        string resourceName,
        string fileName,
        string directory,
        string relativeFolder,
        CancellationToken cancellationToken)
    {
        var bytes = await ReadEmbeddedAsync(resourceName, cancellationToken);
        if (bytes is null)
        {
            return false;
        }

        // El logo se reescribe siempre: es pequeño y debe ser exactamente el fijo.
        await WriteFileIfNeededAsync(
            directory, fileName, bytes, cancellationToken, force: true);
        var changed = true;

        var value = $"{relativeFolder}/{fileName}";
        var setting = await db.Settings
            .FirstOrDefaultAsync(x => x.Key == SettingKeys.LogoImage, cancellationToken);
        var previous = setting?.Value;

        if (setting is null)
        {
            setting = new AppSetting { Key = SettingKeys.LogoImage, Value = value };
            db.Settings.Add(setting);
            changed = true;
        }
        else if (!string.Equals(setting.Value, value, StringComparison.OrdinalIgnoreCase))
        {
            setting.Value = value;
            changed = true;
        }

        if (!string.IsNullOrWhiteSpace(previous) &&
            !string.Equals(previous, value, StringComparison.OrdinalIgnoreCase))
        {
            images.DeleteManaged(previous);
        }

        return changed;
    }

    private static async Task<bool> WriteFileIfNeededAsync(
        string directory,
        string fileName,
        byte[] bytes,
        CancellationToken cancellationToken,
        bool force = false)
    {
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, fileName);
        if (!force && File.Exists(path) && new FileInfo(path).Length == bytes.Length)
        {
            return false;
        }

        await File.WriteAllBytesAsync(path, bytes, cancellationToken);
        return true;
    }

    private static async Task<byte[]?> ReadEmbeddedAsync(
        string resourceName,
        CancellationToken cancellationToken)
    {
        await using var resource = typeof(DefaultAssetSeeder).Assembly
            .GetManifestResourceStream(resourceName);

        if (resource is null)
        {
            return null;
        }

        using var memory = new MemoryStream();
        await resource.CopyToAsync(memory, cancellationToken);
        return memory.ToArray();
    }
}

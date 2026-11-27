using CyberCafe.Domain;
using Microsoft.EntityFrameworkCore;

namespace CyberCafe.Data;

/// <summary>
/// Copia una sola vez los recursos que ya vienen dentro del instalador: logo, QR de
/// cobro y canción de la alarma. Así una instalación nueva arranca con todo listo y
/// sin pedirle a Lumy que busque archivos a mano. Si el dueño los cambia o quita,
/// el marcador evita que se sobrescriban en el próximo arranque.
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

        if (string.Equals(alreadySeeded, "1", StringComparison.Ordinal))
        {
            return;
        }

        images ??= new ProductImageStore();
        sounds ??= new SoundFileStore();

        var changed = false;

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

        changed |= await EnsureAssetAsync(
            db,
            SettingKeys.LogoImage,
            LogoResource,
            "logo-zona-gamer.png",
            images.ImagesDirectory,
            ProductImageStore.RelativeFolder,
            cancellationToken);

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

        changed = true;

        if (changed)
        {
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

        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, fileName);
        if (!File.Exists(path) || new FileInfo(path).Length != bytes.Length)
        {
            await File.WriteAllBytesAsync(path, bytes, cancellationToken);
        }

        if (setting is null)
        {
            setting = new AppSetting { Key = key };
            db.Settings.Add(setting);
        }

        setting.Value = $"{relativeFolder}/{fileName}";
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

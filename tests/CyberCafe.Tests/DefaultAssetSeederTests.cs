using CyberCafe.Data;
using Microsoft.EntityFrameworkCore;

namespace CyberCafe.Tests;

public class DefaultAssetSeederTests
{
    [Fact]
    public async Task La_instalacion_nueva_ya_trae_logo_qr_y_alarma()
    {
        var temp = Path.Combine(Path.GetTempPath(), $"cybercafe-assets-{Guid.NewGuid():N}");
        Directory.CreateDirectory(temp);

        try
        {
            await using var factory = await TestDbFactory.CreateAsync();
            await using var db = factory.CreateDbContext();
            var images = new ProductImageStore(temp);
            var sounds = new SoundFileStore(temp);

            await DefaultAssetSeeder.SeedAsync(db, images, sounds);

            var settings = await db.Settings
                .ToDictionaryAsync(x => x.Key, x => x.Value);

            Assert.Equal("sounds/alarma-bitter-sweet-symphony.mp3", settings[SettingKeys.AlarmSoundFile]);
            Assert.Equal("images/products/qr-banco-fie.png", settings[SettingKeys.QrPaymentImage]);
            Assert.Equal("images/products/logo-zona-gamer.png", settings[SettingKeys.LogoImage]);
            Assert.Equal("1", settings[SettingKeys.DefaultAssetsSeeded]);

            Assert.True(File.Exists(sounds.ResolveManagedPath(settings[SettingKeys.AlarmSoundFile])));
            Assert.True(File.Exists(images.ResolveManagedPath(settings[SettingKeys.QrPaymentImage])));
            Assert.True(File.Exists(images.ResolveManagedPath(settings[SettingKeys.LogoImage])));
            Assert.True(new FileInfo(sounds.ResolveManagedPath(settings[SettingKeys.AlarmSoundFile])).Length > 0);
        }
        finally
        {
            Directory.Delete(temp, recursive: true);
        }
    }

    [Fact]
    public async Task El_logo_zona_gamer_siempre_vuelve_a_series_fijado()
    {
        var temp = Path.Combine(Path.GetTempPath(), $"cybercafe-assets-{Guid.NewGuid():N}");
        Directory.CreateDirectory(temp);

        try
        {
            await using var factory = await TestDbFactory.CreateAsync();
            await using var db = factory.CreateDbContext();
            var images = new ProductImageStore(temp);
            var sounds = new SoundFileStore(temp);

            await DefaultAssetSeeder.SeedAsync(db, images, sounds);

            var logo = await db.Settings.SingleAsync(x => x.Key == SettingKeys.LogoImage);
            logo.Value = string.Empty;
            await db.SaveChangesAsync();

            await DefaultAssetSeeder.SeedAsync(db, images, sounds);

            Assert.Equal("images/products/logo-zona-gamer.png", logo.Value);
            Assert.True(File.Exists(images.ResolveManagedPath(logo.Value)));
        }
        finally
        {
            Directory.Delete(temp, recursive: true);
        }
    }

    [Fact]
    public async Task No_pisar_la_cancion_elegida_por_el_dueno()
    {
        var temp = Path.Combine(Path.GetTempPath(), $"cybercafe-assets-{Guid.NewGuid():N}");
        Directory.CreateDirectory(temp);

        try
        {
            await using var factory = await TestDbFactory.CreateAsync();
            await using var db = factory.CreateDbContext();
            var images = new ProductImageStore(temp);
            var sounds = new SoundFileStore(temp);

            await DefaultAssetSeeder.SeedAsync(db, images, sounds);

            var alarm = await db.Settings.SingleAsync(x => x.Key == SettingKeys.AlarmSoundFile);
            alarm.Value = "sounds/mi-cancion.mp3";
            await db.SaveChangesAsync();

            await DefaultAssetSeeder.SeedAsync(db, images, sounds);

            Assert.Equal("sounds/mi-cancion.mp3", alarm.Value);
        }
        finally
        {
            Directory.Delete(temp, recursive: true);
        }
    }
}

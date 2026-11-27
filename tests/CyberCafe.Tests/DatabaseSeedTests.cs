using CyberCafe.Data;
using CyberCafe.Domain;
using CyberCafe.Domain.Security;
using Microsoft.EntityFrameworkCore;

namespace CyberCafe.Tests;

public class DatabaseSeedTests
{
    [Fact]
    public async Task Crea_los_recursos_y_perfiles_iniciales()
    {
        await using var factory = await TestDbFactory.CreateAsync();
        await using var db = factory.CreateDbContext();

        Assert.Equal(14, await db.Resources.CountAsync(x => x.Type == ResourceType.Pc));
        Assert.Equal(3, await db.Resources.CountAsync(x => x.Type == ResourceType.Billar));
        Assert.Equal(2, await db.Resources.CountAsync(x => x.Type == ResourceType.Ps5));

        Assert.Equal(4, await db.Employees.CountAsync(x => x.IsActive));
        Assert.True(await db.Employees.AnyAsync(x => x.DisplayName == "Andres" && x.IsActive));
        Assert.False(await db.Employees.AnyAsync(x => x.DisplayName == "Victor" && x.IsActive));
        Assert.Equal(3, await db.RatePlans.CountAsync());
        Assert.True(await db.Products.CountAsync() >= 6);

        var staffHash = await db.Settings
            .Where(x => x.Key == SettingKeys.StaffPasswordHash)
            .Select(x => x.Value)
            .SingleAsync();
        var ownerHash = await db.Settings
            .Where(x => x.Key == SettingKeys.OwnerPasswordHash)
            .Select(x => x.Value)
            .SingleAsync();
        var agentKey = await db.Settings
            .Where(x => x.Key == SettingKeys.AgentKey)
            .Select(x => x.Value)
            .SingleAsync();

        Assert.True(PasswordHasher.Verify(DatabaseInitializer.DefaultStaffPassword, staffHash));
        Assert.True(PasswordHasher.Verify(DatabaseInitializer.DefaultOwnerPassword, ownerHash));
        Assert.False(string.IsNullOrWhiteSpace(agentKey));
    }

    [Fact]
    public async Task La_clave_de_agentes_es_corta_y_facil_de_leer()
    {
        await using var factory = await TestDbFactory.CreateAsync();
        await using var db = factory.CreateDbContext();

        var key = await db.Settings
            .Where(x => x.Key == SettingKeys.AgentKey)
            .Select(x => x.Value)
            .SingleAsync();

        Assert.Matches(@"^[A-HJ-NP-Z2-9]{4}-[A-HJ-NP-Z2-9]{4}$", key);
        Assert.DoesNotContain("I", key);
        Assert.DoesNotContain("O", key);
        Assert.DoesNotContain("0", key);
        Assert.DoesNotContain("1", key);
    }

    [Fact]
    public async Task Una_clave_larga_existente_se_cambia_por_una_corta_sin_perder_la_antigua()
    {
        await using var factory = await TestDbFactory.CreateAsync();
        const string legacyKey = "0123456789ABCDEF0123456789ABCDEF";

        await using (var db = factory.CreateDbContext())
        {
            var setting = await db.Settings.SingleAsync(x => x.Key == SettingKeys.AgentKey);
            setting.Value = legacyKey;
            await db.SaveChangesAsync();
        }

        await using (var db = factory.CreateDbContext())
        {
            await DatabaseInitializer.InitializeAsync(db, seedDefaultAssets: false);
        }

        await using (var db = factory.CreateDbContext())
        {
            var keys = await db.Settings
                .Where(x => x.Key == SettingKeys.AgentKey || x.Key == SettingKeys.LegacyAgentKey)
                .ToDictionaryAsync(x => x.Key, x => x.Value);

            Assert.Matches(@"^[A-HJ-NP-Z2-9]{4}-[A-HJ-NP-Z2-9]{4}$", keys[SettingKeys.AgentKey]);
            Assert.Equal(legacyKey, keys[SettingKeys.LegacyAgentKey]);
        }
    }

    [Fact]
    public async Task Agrega_la_columna_de_imagen_a_una_base_de_datos_existente()
    {
        await using var factory = await TestDbFactory.CreateAsync();

        await using (var db = factory.CreateDbContext())
        {
            await db.Database.ExecuteSqlRawAsync("ALTER TABLE Products DROP COLUMN ImageSource;");
        }

        await using (var db = factory.CreateDbContext())
        {
            await DatabaseInitializer.InitializeAsync(db, seedDefaultAssets: false);

            var product = await db.Products.FirstAsync();
            product.ImageSource = "images/products/prueba.png";
            await db.SaveChangesAsync();
        }

        await using (var check = factory.CreateDbContext())
        {
            var product = await check.Products.FirstAsync();
            Assert.Equal("images/products/prueba.png", product.ImageSource);
        }
    }

    [Fact]
    public async Task Actualiza_los_perfiles_de_una_base_de_datos_existente()
    {
        await using var factory = await TestDbFactory.CreateAsync();

        await using (var db = factory.CreateDbContext())
        {
            var andres = await db.Employees.SingleAsync(x => x.DisplayName == "Andres");
            andres.IsActive = false;
            db.Employees.Add(new Employee
            {
                DisplayName = "Victor",
                Role = EmployeeRole.Staff,
                SortOrder = 9,
                IsActive = true,
            });
            await db.SaveChangesAsync();
        }

        await using (var db = factory.CreateDbContext())
        {
            await DatabaseInitializer.InitializeAsync(db, seedDefaultAssets: false);
        }

        await using (var check = factory.CreateDbContext())
        {
            Assert.True((await check.Employees
                .SingleAsync(x => x.DisplayName == "Andres")).IsActive);
            Assert.False((await check.Employees
                .SingleAsync(x => x.DisplayName == "Victor")).IsActive);
        }
    }

    [Fact]
    public async Task No_permite_dos_sesiones_activas_en_el_mismo_recurso()
    {
        await using var factory = await TestDbFactory.CreateAsync();
        await using var db = factory.CreateDbContext();

        var employee = await db.Employees.FirstAsync();
        var resource = await db.Resources.FirstAsync();

        var shift = new Shift
        {
            EmployeeId = employee.Id,
            OpenedAt = DateTimeOffset.UtcNow,
            OpeningCash = 0m,
            Status = ShiftStatus.Open,
        };
        db.Shifts.Add(shift);
        await db.SaveChangesAsync();

        db.Sessions.Add(new CafeSession
        {
            ResourceId = resource.Id,
            EmployeeId = employee.Id,
            ShiftId = shift.Id,
            StartedAt = DateTimeOffset.UtcNow,
            Status = SessionStatus.Active,
        });
        await db.SaveChangesAsync();

        db.Sessions.Add(new CafeSession
        {
            ResourceId = resource.Id,
            EmployeeId = employee.Id,
            ShiftId = shift.Id,
            StartedAt = DateTimeOffset.UtcNow,
            Status = SessionStatus.Active,
        });

        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }
}

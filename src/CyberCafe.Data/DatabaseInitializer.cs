using System.Data;
using System.Security.Cryptography;
using CyberCafe.Domain;
using CyberCafe.Domain.Security;
using Microsoft.EntityFrameworkCore;

namespace CyberCafe.Data;

public static class DatabaseInitializer
{
    public const string DefaultStaffPassword = "1234";
    public const string DefaultOwnerPassword = "admin";

    public static async Task InitializeAsync(
        CafeDbContext db,
        CancellationToken cancellationToken = default,
        bool seedDefaultAssets = true)
    {
        await db.Database.EnsureCreatedAsync(cancellationToken);
        await EnsureColumnAsync(db, "Products", "ImageSource", cancellationToken);
        await EnsureColumnAsync(db, "Products", "BaseStock", cancellationToken, "INTEGER", "NULL");
        await EnsureColumnAsync(db, "Employees", "PhotoSource", cancellationToken);
        await EnsureColumnAsync(db, "Shifts", "InitialProductCounts", cancellationToken);
        await EnsureColumnAsync(db, "Sessions", "ControllerCount", cancellationToken, "INTEGER", "1");

        // Bases anteriores: el stock configurado por el dueño pasa a ser también la
        // cantidad base a la que se restablecen los productos al cerrar un turno.
        await db.Database.ExecuteSqlRawAsync(
            "UPDATE Products SET BaseStock = Stock WHERE BaseStock IS NULL AND Stock IS NOT NULL;",
            cancellationToken);
        await SeedAsync(db, cancellationToken);

        if (seedDefaultAssets)
        {
            await DefaultAssetSeeder.SeedAsync(db, cancellationToken: cancellationToken);
        }
    }

    /// <summary>
    /// EnsureCreated no modifica bases de datos que ya existen. Esta migración mínima
    /// agrega columnas nuevas a instalaciones anteriores sin perder datos.
    /// </summary>
    private static async Task EnsureColumnAsync(
        CafeDbContext db,
        string table,
        string column,
        CancellationToken cancellationToken,
        string columnType = "TEXT",
        string defaultSql = "NULL")
    {
        var connection = db.Database.GetDbConnection();
        var shouldClose = connection.State != ConnectionState.Open;

        if (shouldClose)
        {
            await connection.OpenAsync(cancellationToken);
        }

        try
        {
            var hasColumn = false;

            await using (var command = connection.CreateCommand())
            {
                command.CommandText = $"PRAGMA table_info({table});";
                await using var reader = await command.ExecuteReaderAsync(cancellationToken);
                while (await reader.ReadAsync(cancellationToken))
                {
                    if (string.Equals(reader.GetString(1), column, StringComparison.OrdinalIgnoreCase))
                    {
                        hasColumn = true;
                        break;
                    }
                }
            }

            if (!hasColumn)
            {
                await using var alter = connection.CreateCommand();
                alter.CommandText = $"ALTER TABLE {table} ADD COLUMN {column} {columnType} DEFAULT {defaultSql};";
                await alter.ExecuteNonQueryAsync(cancellationToken);
            }
        }
        finally
        {
            if (shouldClose)
            {
                await connection.CloseAsync();
            }
        }
    }

    public static async Task SeedAsync(
        CafeDbContext db,
        CancellationToken cancellationToken = default)
    {
        await SeedSettingsAsync(db, cancellationToken);
        await SeedEmployeesAsync(db, cancellationToken);
        await ReconcileEmployeesAsync(db, cancellationToken);
        await SeedRatePlansAsync(db, cancellationToken);
        await SeedResourcesAsync(db, cancellationToken);
        await SeedProductsAsync(db, cancellationToken);

        await db.SaveChangesAsync(cancellationToken);
    }

    private static async Task SeedSettingsAsync(CafeDbContext db, CancellationToken ct)
    {
        var defaults = new Dictionary<string, string>
        {
            [SettingKeys.Port] = "5080",
            [SettingKeys.AgentKey] = GenerateAgentKey(),
            [SettingKeys.StaffPasswordHash] = PasswordHasher.Hash(DefaultStaffPassword),
            [SettingKeys.OwnerPasswordHash] = PasswordHasher.Hash(DefaultOwnerPassword),
            [SettingKeys.QrPaymentImage] = string.Empty,
            [SettingKeys.LogoImage] = string.Empty,
            [SettingKeys.DefaultAssetsSeeded] = "0",
        };

        var existing = await db.Settings
            .Select(x => x.Key)
            .ToListAsync(ct);
        var existingSet = existing.ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var (key, value) in defaults)
        {
            if (!existingSet.Contains(key))
            {
                db.Settings.Add(new AppSetting { Key = key, Value = value });
            }
        }

        // Instalaciones anteriores tenían una clave hexadecimal de 32 caracteres.
        // Se guarda como clave antigua (sigue siendo válida) y se estrena una corta.
        var stored = await db.Settings
            .FirstOrDefaultAsync(x => x.Key == SettingKeys.AgentKey, ct);
        if (stored is not null && IsLegacyAgentKey(stored.Value))
        {
            if (!existingSet.Contains(SettingKeys.LegacyAgentKey))
            {
                db.Settings.Add(new AppSetting
                {
                    Key = SettingKeys.LegacyAgentKey,
                    Value = stored.Value,
                });
            }

            stored.Value = GenerateAgentKey();
        }
    }

    private static async Task SeedEmployeesAsync(CafeDbContext db, CancellationToken ct)
    {
        if (await db.Employees.AnyAsync(ct))
        {
            return;
        }

        db.Employees.AddRange(
            new Employee { DisplayName = "Dueño", Role = EmployeeRole.Owner, SortOrder = 0 },
            new Employee { DisplayName = "Luis", Role = EmployeeRole.Staff, SortOrder = 1 },
            new Employee { DisplayName = "Andres", Role = EmployeeRole.Staff, SortOrder = 2 },
            new Employee { DisplayName = "Willy", Role = EmployeeRole.Staff, SortOrder = 3 });
    }

    /// <summary>
    /// Ajusta los perfiles de instalaciones que ya existen. No se borra a Victor para
    /// no romper turnos o ventas históricas: simplemente se desactiva y deja de
    /// aparecer en el login. Andres se agrega (o reactiva) con su lugar en la lista.
    /// </summary>
    private static async Task ReconcileEmployeesAsync(CafeDbContext db, CancellationToken ct)
    {
        var employees = await db.Employees.ToListAsync(ct);
        if (employees.Count == 0)
        {
            return;
        }

        var andres = employees.FirstOrDefault(x =>
            string.Equals(x.DisplayName, "Andres", StringComparison.OrdinalIgnoreCase));

        if (andres is null)
        {
            db.Employees.Add(new Employee
            {
                DisplayName = "Andres",
                Role = EmployeeRole.Staff,
                SortOrder = 2,
                IsActive = true,
            });
        }
        else
        {
            andres.Role = EmployeeRole.Staff;
            andres.SortOrder = 2;
            andres.IsActive = true;
        }

        var victor = employees.FirstOrDefault(x =>
            string.Equals(x.DisplayName, "Victor", StringComparison.OrdinalIgnoreCase));

        if (victor is not null)
        {
            victor.IsActive = false;
        }
    }

    private static async Task SeedRatePlansAsync(CafeDbContext db, CancellationToken ct)
    {
        if (await db.RatePlans.AnyAsync(ct))
        {
            return;
        }

        db.RatePlans.AddRange(
            new RatePlan
            {
                Name = "PC estándar",
                ResourceType = ResourceType.Pc,
                PricePerHour = 4m,
                MinimumMinutes = 30,
                BillingIncrementMinutes = 30,
                GraceMinutes = 0,
                IsActive = true,
            },
            new RatePlan
            {
                Name = "Billar",
                ResourceType = ResourceType.Billar,
                PricePerHour = 8m,
                MinimumMinutes = 30,
                BillingIncrementMinutes = 30,
                GraceMinutes = 0,
                IsActive = true,
            },
            new RatePlan
            {
                Name = "PlayStation 5",
                ResourceType = ResourceType.Ps5,
                PricePerHour = 10m,
                MinimumMinutes = 30,
                BillingIncrementMinutes = 30,
                GraceMinutes = 0,
                IsActive = true,
            });

        // Guardamos antes de asignar planes a los recursos.
        await db.SaveChangesAsync(ct);
    }

    private static async Task SeedResourcesAsync(CafeDbContext db, CancellationToken ct)
    {
        if (await db.Resources.AnyAsync(ct))
        {
            return;
        }

        var plans = await db.RatePlans.ToListAsync(ct);
        var pcPlan = plans.First(x => x.ResourceType == ResourceType.Pc);
        var billarPlan = plans.First(x => x.ResourceType == ResourceType.Billar);
        var ps5Plan = plans.First(x => x.ResourceType == ResourceType.Ps5);

        var order = 0;
        for (var i = 1; i <= 14; i++)
        {
            db.Resources.Add(new Resource
            {
                Code = $"PC-{i:00}",
                Name = $"PC {i:00}",
                Type = ResourceType.Pc,
                Section = ResourceSection.General,
                IpAddress = $"192.168.1.{100 + i}",
                RatePlanId = pcPlan.Id,
                SortOrder = order++,
                IsActive = true,
                Notes = "IP de ejemplo: ajústala a la IP real del equipo.",
            });
        }

        for (var i = 1; i <= 3; i++)
        {
            db.Resources.Add(new Resource
            {
                Code = $"BILLAR-{i}",
                Name = $"Billar {i}",
                Type = ResourceType.Billar,
                Section = ResourceSection.General,
                RatePlanId = billarPlan.Id,
                SortOrder = order++,
                IsActive = true,
            });
        }

        for (var i = 1; i <= 2; i++)
        {
            db.Resources.Add(new Resource
            {
                Code = $"PS5-{i}",
                Name = $"PlayStation 5 · {i}",
                Type = ResourceType.Ps5,
                Section = ResourceSection.General,
                RatePlanId = ps5Plan.Id,
                SortOrder = order++,
                IsActive = true,
            });
        }
    }

    private static async Task SeedProductsAsync(CafeDbContext db, CancellationToken ct)
    {
        if (await db.Products.AnyAsync(ct))
        {
            return;
        }

        var order = 0;
        db.Products.AddRange(
            new Product { Name = "Soda 350 ml", Category = ProductCategory.Soda, Price = 3m, Stock = 48, SortOrder = order++ },
            new Product { Name = "Agua 600 ml", Category = ProductCategory.Soda, Price = 2m, Stock = 36, SortOrder = order++ },
            new Product { Name = "Jugo / refresco", Category = ProductCategory.Soda, Price = 4m, Stock = 24, SortOrder = order++ },
            new Product { Name = "Galletas", Category = ProductCategory.Snack, Price = 2m, Stock = 40, SortOrder = order++ },
            new Product { Name = "Papas fritas", Category = ProductCategory.Snack, Price = 3m, Stock = 30, SortOrder = order++ },
            new Product { Name = "Chocolate", Category = ProductCategory.Snack, Price = 3m, Stock = 30, SortOrder = order++ },
            new Product { Name = "Cerveza", Category = ProductCategory.Alcohol, Price = 8m, Stock = 48, SortOrder = order++ },
            new Product { Name = "Cubata", Category = ProductCategory.Alcohol, Price = 15m, Stock = null, SortOrder = order++ },
            new Product { Name = "Botella (bar)", Category = ProductCategory.Alcohol, Price = 40m, Stock = null, SortOrder = order++ });
    }

    /// <summary>Caracteres ambiguos excluidos: I, O, 0 y 1.</summary>
    private const string AgentKeyAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    /// <summary>Clave corta y fácil de dictar: 8 caracteres agrupados como XXXX-XXXX.</summary>
    private static string GenerateAgentKey()
    {
        Span<char> key = stackalloc char[9];
        for (var i = 0; i < key.Length; i++)
        {
            key[i] = i == 4
                ? '-'
                : AgentKeyAlphabet[RandomNumberGenerator.GetInt32(AgentKeyAlphabet.Length)];
        }

        return new string(key);
    }

    private static bool IsLegacyAgentKey(string value)
        => value.Length == 32 && value.All(Uri.IsHexDigit);
}

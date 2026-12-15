using CyberCafe.Contracts;
using CyberCafe.Data;
using CyberCafe.Domain;
using CyberCafe.Server;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace CyberCafe.Tests;

public class CentralServiceTests
{
    private static readonly DateTimeOffset Start = new(2026, 3, 10, 18, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Turno_de_billar_cobra_y_cierra_caja()
    {
        var fixture = await CreateFixtureAsync();
        await using var _ = fixture;

        var luis = await GetEmployeeIdAsync(fixture.Factory, "Luis");
        var login = await fixture.Service.LoginAsync(luis, "1234");
        Assert.True(login.Success);
        Assert.True(login.MustOpenShift);

        var opened = await fixture.Service.OpenShiftAsync(new OpenShiftRequest(luis, 100m));
        Assert.True(opened.Success, opened.Message);

        var billar = await GetResourceAsync(fixture.Factory, ResourceType.Billar);
        var started = await fixture.Service.StartSessionAsync(
            new StartSessionRequest(billar, SessionMode.Open, null, PaymentMethod.Cash),
            luis);
        Assert.True(started.Success, started.Message);

        fixture.Time.Advance(TimeSpan.FromMinutes(65));

        var stopped = await fixture.Service.StopSessionAsync(
            new StopSessionRequest(started.Id!.Value, PaymentMethod.Cash),
            luis);
        Assert.True(stopped.Success, stopped.Message);
        Assert.Contains("12", stopped.Message);

        var snapshot = await fixture.Service.GetSnapshotAsync(luis);
        Assert.NotNull(snapshot.CurrentShift);
        Assert.Equal(12m, snapshot.CurrentShift!.TotalSales);
        Assert.Equal(12m, snapshot.CurrentShift.SessionSales);
        Assert.Equal(112m, snapshot.CurrentShift.ExpectedCash);
        Assert.Equal(1, snapshot.CurrentShift.SessionCount);

        var closed = await fixture.Service.CloseShiftAsync(
            new CloseShiftRequest(snapshot.CurrentShift.ShiftId, 112m),
            luis);
        Assert.True(closed.Success, closed.Message);

        var after = await fixture.Service.GetSnapshotAsync(luis);
        Assert.Null(after.CurrentShift);
        var last = after.RecentShifts.First();
        Assert.Equal(ShiftStatus.Closed, last.Status);
        Assert.Equal(0m, last.Difference);
        Assert.Equal(112m, last.CountedCash);
    }

    [Fact]
    public async Task Prepago_de_pc_cobra_adelantado_y_luego_el_extra()
    {
        var fixture = await CreateFixtureAsync();
        await using var _ = fixture;

        var luis = await GetEmployeeIdAsync(fixture.Factory, "Luis");
        await fixture.Service.LoginAsync(luis, "1234");
        await fixture.Service.OpenShiftAsync(new OpenShiftRequest(luis, 0m));

        var agentKey = await GetAgentKeyAsync(fixture.Factory);
        var pc = await GetResourceAsync(fixture.Factory, ResourceType.Pc);

        var registration = await fixture.Service.RegisterAgentAsync(
            new AgentRegistration("PC-01", agentKey, "TEST-PC", "192.168.1.101", "1.0.0", "Windows"),
            "conn-test",
            "192.168.1.101");
        Assert.True(registration.Success, registration.Message);
        Assert.True(fixture.Registry.IsOnline(pc));

        var started = await fixture.Service.StartSessionAsync(
            new StartSessionRequest(pc, SessionMode.Prepaid, 60, PaymentMethod.Cash),
            luis);
        Assert.True(started.Success, started.Message);
        Assert.Contains("4", started.Message);

        fixture.Time.Advance(TimeSpan.FromMinutes(70));

        var stopped = await fixture.Service.StopSessionAsync(
            new StopSessionRequest(started.Id!.Value, PaymentMethod.Qr),
            luis);
        Assert.True(stopped.Success, stopped.Message);

        var snapshot = await fixture.Service.GetSnapshotAsync(luis);
        Assert.NotNull(snapshot.CurrentShift);
        Assert.Equal(6m, snapshot.CurrentShift!.TotalSales);
        Assert.Equal(4m, snapshot.CurrentShift.CashSales);
        Assert.Equal(2m, snapshot.CurrentShift.QrSales);
        Assert.Equal(4m, snapshot.CurrentShift.ExpectedCash);
    }

    [Fact]
    public async Task El_prepago_se_finaliza_solo_al_agotarse_el_tiempo()
    {
        var fixture = await CreateFixtureAsync();
        await using var _ = fixture;

        var luis = await GetEmployeeIdAsync(fixture.Factory, "Luis");
        await fixture.Service.LoginAsync(luis, "1234");
        await fixture.Service.OpenShiftAsync(new OpenShiftRequest(luis, 0m));

        var billar = await GetResourceAsync(fixture.Factory, ResourceType.Billar);
        var started = await fixture.Service.StartSessionAsync(
            new StartSessionRequest(billar, SessionMode.Prepaid, 30, PaymentMethod.Cash),
            luis);
        Assert.True(started.Success, started.Message);

        fixture.Time.Advance(TimeSpan.FromMinutes(31));
        await fixture.Service.AutoExpireAsync();

        await using var db = fixture.Factory.CreateDbContext();
        var session = await db.Sessions.FindAsync(started.Id!.Value);
        Assert.NotNull(session);
        Assert.Equal(SessionStatus.Finished, session!.Status);
        Assert.Equal("Tiempo prepago agotado", session.EndReason);

        var snapshot = await fixture.Service.GetSnapshotAsync(luis);
        Assert.Equal(4m, snapshot.CurrentShift!.TotalSales);
    }

    [Fact]
    public async Task La_alarma_avisa_cuando_un_billar_agota_su_tiempo()
    {
        var fixture = await CreateFixtureAsync();
        await using var _ = fixture;

        var luis = await GetEmployeeIdAsync(fixture.Factory, "Luis");
        await fixture.Service.LoginAsync(luis, "1234");
        await fixture.Service.OpenShiftAsync(new OpenShiftRequest(luis, 0m));

        var billar = await GetResourceAsync(fixture.Factory, ResourceType.Billar);
        var started = await fixture.Service.StartSessionAsync(
            new StartSessionRequest(billar, SessionMode.Prepaid, 30, PaymentMethod.Cash),
            luis);
        Assert.True(started.Success, started.Message);

        SessionExpiredNotice? notice = null;
        fixture.Service.SessionTimeExpired += value => notice = value;

        fixture.Time.Advance(TimeSpan.FromMinutes(31));
        await fixture.Service.AutoExpireAsync();

        Assert.NotNull(notice);
        Assert.Equal(billar, notice!.ResourceId);
        Assert.Equal(ResourceType.Billar, notice.ResourceType);
        Assert.False(string.IsNullOrWhiteSpace(notice.ResourceName));
    }

    [Fact]
    public async Task El_sonido_de_la_alarma_se_guarda_y_se_expone_en_el_snapshot()
    {
        var temp = Path.Combine(Path.GetTempPath(), $"cybercafe-sound-{Guid.NewGuid():N}");
        Directory.CreateDirectory(temp);

        try
        {
            var sounds = new SoundFileStore(temp);
            var fixture = await CreateFixtureAsync(sounds: sounds);
            await using var _ = fixture;

            var owner = await GetEmployeeIdAsync(fixture.Factory, "Dueño");
            var source = Path.Combine(temp, "mi-alarma.wav");
            await File.WriteAllBytesAsync(source, MinimalWav());

            var saved = await fixture.Service.UpdateAlarmSoundAsync(source, owner);
            Assert.True(saved.Success, saved.Message);

            var snapshot = await fixture.Service.GetSnapshotAsync(owner);
            Assert.False(string.IsNullOrWhiteSpace(snapshot.AlarmSound));
            Assert.StartsWith("sounds/", snapshot.AlarmSound);
            Assert.True(File.Exists(sounds.ResolveManagedPath(snapshot.AlarmSound!)));

            var cleared = await fixture.Service.UpdateAlarmSoundAsync(null, owner);
            Assert.True(cleared.Success, cleared.Message);

            var after = await fixture.Service.GetSnapshotAsync(owner);
            Assert.True(string.IsNullOrWhiteSpace(after.AlarmSound));
        }
        finally
        {
            if (Directory.Exists(temp))
            {
                Directory.Delete(temp, recursive: true);
            }
        }
    }

    [Fact]
    public async Task El_audio_de_la_alarma_debe_tener_un_formato_compatible()
    {
        var temp = Path.Combine(Path.GetTempPath(), $"cybercafe-sound-{Guid.NewGuid():N}");
        Directory.CreateDirectory(temp);

        try
        {
            var sounds = new SoundFileStore(temp);
            var fixture = await CreateFixtureAsync(sounds: sounds);
            await using var _ = fixture;

            var owner = await GetEmployeeIdAsync(fixture.Factory, "Dueño");
            var source = Path.Combine(temp, "alarma.txt");
            await File.WriteAllBytesAsync(source, OnePixelPng);

            var saved = await fixture.Service.UpdateAlarmSoundAsync(source, owner);
            Assert.False(saved.Success);
            Assert.Contains("audio compatible", saved.Message);
        }
        finally
        {
            if (Directory.Exists(temp))
            {
                Directory.Delete(temp, recursive: true);
            }
        }
    }

    [Fact]
    public async Task El_audio_WAV_debe_ser_un_WAV_real()
    {
        var temp = Path.Combine(Path.GetTempPath(), $"cybercafe-sound-{Guid.NewGuid():N}");
        Directory.CreateDirectory(temp);

        try
        {
            var sounds = new SoundFileStore(temp);
            var fixture = await CreateFixtureAsync(sounds: sounds);
            await using var _ = fixture;

            var owner = await GetEmployeeIdAsync(fixture.Factory, "Dueño");
            var source = Path.Combine(temp, "falso.wav");
            await File.WriteAllBytesAsync(source, OnePixelPng);

            var saved = await fixture.Service.UpdateAlarmSoundAsync(source, owner);
            Assert.False(saved.Success);
            Assert.Contains("WAV no es válido", saved.Message);
        }
        finally
        {
            if (Directory.Exists(temp))
            {
                Directory.Delete(temp, recursive: true);
            }
        }
    }

    [Fact]
    public async Task La_clave_de_duenio_se_puede_verificar_sin_desbloquear()
    {
        var fixture = await CreateFixtureAsync();
        await using var _ = fixture;

        var ok = await fixture.Service.VerifyOwnerPasswordAsync("admin");
        Assert.True(ok.Success, ok.Message);

        var bad = await fixture.Service.VerifyOwnerPasswordAsync("1234");
        Assert.False(bad.Success);
    }

    [Fact]
    public async Task Al_iniciar_una_sesion_se_envia_la_orden_al_agente()
    {
        var fixture = await CreateFixtureAsync();
        await using var _ = fixture;

        var luis = await GetEmployeeIdAsync(fixture.Factory, "Luis");
        await fixture.Service.LoginAsync(luis, "1234");
        await fixture.Service.OpenShiftAsync(new OpenShiftRequest(luis, 0m));

        var agentKey = await GetAgentKeyAsync(fixture.Factory);
        var pc = await GetResourceAsync(fixture.Factory, ResourceType.Pc);

        var registration = await fixture.Service.RegisterAgentAsync(
            new AgentRegistration("PC-01", agentKey, "TEST-PC", "192.168.1.101", "1.0.0", "Windows"),
            "conn-command",
            "192.168.1.101");
        Assert.True(registration.Success, registration.Message);

        var started = await fixture.Service.StartSessionAsync(
            new StartSessionRequest(pc, SessionMode.Prepaid, 60, PaymentMethod.Cash),
            luis);
        Assert.True(started.Success, started.Message);

        Assert.Contains(
            fixture.Hub.Proxy.Messages,
            message => message.Method == AgentHubMethods.ReceiveCommand &&
                       message.Args.Length > 0 &&
                       message.Args[0] is AgentCommand
                       {
                           Type: AgentCommandType.StartSession,
                           StartedAtUtc: not null,
                           PricePerHour: > 0m,
                           MinimumMinutes: > 0,
                           BillingIncrementMinutes: > 0,
                       });
    }

    [Fact]
    public async Task Agentes_ya_configurados_seguen_conectando_con_la_clave_antigua()
    {
        var fixture = await CreateFixtureAsync();
        await using var _ = fixture;

        const string legacyKey = "0123456789ABCDEF0123456789ABCDEF";
        const string shortKey = "K7M2-Q9MB";

        await using (var db = fixture.Factory.CreateDbContext())
        {
            var setting = await db.Settings.SingleAsync(x => x.Key == SettingKeys.AgentKey);
            setting.Value = shortKey;
            db.Settings.Add(new AppSetting { Key = SettingKeys.LegacyAgentKey, Value = legacyKey });
            await db.SaveChangesAsync();
        }

        var oldAgent = await fixture.Service.RegisterAgentAsync(
            new AgentRegistration("PC-01", legacyKey, "PC-VIEJO", null, "1.0.0", "Windows"),
            "conn-old",
            null);
        Assert.True(oldAgent.Success, oldAgent.Message);

        var newAgent = await fixture.Service.RegisterAgentAsync(
            new AgentRegistration("PC-02", shortKey, "PC-NUEVO", null, "1.0.0", "Windows"),
            "conn-new",
            null);
        Assert.True(newAgent.Success, newAgent.Message);
    }

    [Fact]
    public async Task Un_empleado_no_puede_cerrar_la_sesion_de_otro()    {
        var fixture = await CreateFixtureAsync();
        await using var _ = fixture;

        var luis = await GetEmployeeIdAsync(fixture.Factory, "Luis");
        var andres = await GetEmployeeIdAsync(fixture.Factory, "Andres");
        await fixture.Service.LoginAsync(luis, "1234");
        await fixture.Service.LoginAsync(andres, "1234");
        await fixture.Service.OpenShiftAsync(new OpenShiftRequest(luis, 0m));
        await fixture.Service.OpenShiftAsync(new OpenShiftRequest(andres, 0m));

        var billar = await GetResourceAsync(fixture.Factory, ResourceType.Billar);
        var started = await fixture.Service.StartSessionAsync(
            new StartSessionRequest(billar, SessionMode.Open, null, PaymentMethod.Cash),
            luis);
        Assert.True(started.Success, started.Message);

        var stopped = await fixture.Service.StopSessionAsync(
            new StopSessionRequest(started.Id!.Value, PaymentMethod.Cash),
            andres);
        Assert.False(stopped.Success);
        Assert.Contains("inició", stopped.Message);
    }

    [Fact]
    public async Task Un_producto_guarda_la_imagen_local_y_la_expone_en_el_snapshot()
    {
        var dataDir = Path.Combine(
            Path.GetTempPath(),
            "cybercafe-tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dataDir);
        var sourcePath = Path.Combine(dataDir, "soda.png");
        await File.WriteAllBytesAsync(sourcePath, OnePixelPng);

        try
        {
            var fixture = await CreateFixtureAsync(new ProductImageStore(dataDir));
            await using var _ = fixture;

            var owner = await GetEmployeeIdAsync(fixture.Factory, "Dueño");
            var created = await fixture.Service.UpsertProductAsync(
                new ProductUpsertRequest(
                    null, "Soda con foto", ProductCategory.Soda, 3m, 10, true, sourcePath),
                owner);
            Assert.True(created.Success, created.Message);

            var snapshot = await fixture.Service.GetSnapshotAsync(owner);
            var product = snapshot.Products.Single(x => x.Name == "Soda con foto");
            Assert.NotNull(product.ImageSource);
            Assert.StartsWith(
                $"{ProductImageStore.RelativeFolder}/",
                product.ImageSource);

            var storedPath = Path.Combine(
                dataDir,
                product.ImageSource!.Replace('/', Path.DirectorySeparatorChar));
            Assert.True(File.Exists(storedPath));

            var cleared = await fixture.Service.UpsertProductAsync(
                new ProductUpsertRequest(
                    product.Id, product.Name, product.Category, product.Price, product.Stock, true, null),
                owner);
            Assert.True(cleared.Success, cleared.Message);
            Assert.False(File.Exists(storedPath));

            var after = await fixture.Service.GetSnapshotAsync(owner);
            Assert.Null(after.Products.Single(x => x.Id == product.Id).ImageSource);
        }
        finally
        {
            try
            {
                Directory.Delete(dataDir, recursive: true);
            }
            catch
            {
                // Limpieza best-effort del directorio temporal.
            }
        }
    }

    [Fact]
    public async Task La_imagen_del_QR_se_guarda_y_se_expone_en_el_snapshot()
    {
        var dataDir = Path.Combine(
            Path.GetTempPath(),
            "cybercafe-tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dataDir);
        var sourcePath = Path.Combine(dataDir, "qr.png");
        await File.WriteAllBytesAsync(sourcePath, OnePixelPng);

        try
        {
            var fixture = await CreateFixtureAsync(new ProductImageStore(dataDir));
            await using var _ = fixture;

            var owner = await GetEmployeeIdAsync(fixture.Factory, "Dueño");
            var updated = await fixture.Service.UpdateQrPaymentImageAsync(sourcePath, owner);
            Assert.True(updated.Success, updated.Message);

            var snapshot = await fixture.Service.GetSnapshotAsync(owner);
            Assert.NotNull(snapshot.QrPaymentImage);
            Assert.StartsWith(
                $"{ProductImageStore.RelativeFolder}/",
                snapshot.QrPaymentImage);

            var storedPath = Path.Combine(
                dataDir,
                snapshot.QrPaymentImage!.Replace('/', Path.DirectorySeparatorChar));
            Assert.True(File.Exists(storedPath));

            var cleared = await fixture.Service.UpdateQrPaymentImageAsync(null, owner);
            Assert.True(cleared.Success, cleared.Message);
            Assert.False(File.Exists(storedPath));

            var after = await fixture.Service.GetSnapshotAsync(owner);
            Assert.True(string.IsNullOrWhiteSpace(after.QrPaymentImage));
        }
        finally
        {
            try
            {
                Directory.Delete(dataDir, recursive: true);
            }
            catch
            {
                // Limpieza best-effort del directorio temporal.
            }
        }
    }

    [Fact]
    public async Task El_logo_del_negocio_se_guarda_y_se_expone_en_el_snapshot()
    {
        var dataDir = Path.Combine(
            Path.GetTempPath(),
            "cybercafe-tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dataDir);
        var sourcePath = Path.Combine(dataDir, "logo.png");
        await File.WriteAllBytesAsync(sourcePath, OnePixelPng);

        try
        {
            var fixture = await CreateFixtureAsync(new ProductImageStore(dataDir));
            await using var _ = fixture;

            var owner = await GetEmployeeIdAsync(fixture.Factory, "Dueño");
            var updated = await fixture.Service.UpdateLogoImageAsync(sourcePath, owner);
            Assert.True(updated.Success, updated.Message);

            var snapshot = await fixture.Service.GetSnapshotAsync(owner);
            Assert.NotNull(snapshot.LogoImage);
            Assert.StartsWith(
                $"{ProductImageStore.RelativeFolder}/",
                snapshot.LogoImage);

            var storedPath = Path.Combine(
                dataDir,
                snapshot.LogoImage!.Replace('/', Path.DirectorySeparatorChar));
            Assert.True(File.Exists(storedPath));

            var cleared = await fixture.Service.UpdateLogoImageAsync(null, owner);
            Assert.True(cleared.Success, cleared.Message);
            Assert.False(File.Exists(storedPath));

            var after = await fixture.Service.GetSnapshotAsync(owner);
            Assert.True(string.IsNullOrWhiteSpace(after.LogoImage));
        }
        finally
        {
            try
            {
                Directory.Delete(dataDir, recursive: true);
            }
            catch
            {
                // Limpieza best-effort del directorio temporal.
            }
        }
    }

    [Fact]
    public async Task El_duenio_puede_agregar_otra_consola()
    {
        var fixture = await CreateFixtureAsync();
        await using var _ = fixture;

        var owner = await GetEmployeeIdAsync(fixture.Factory, "Dueño");
        int planId;
        await using (var db = fixture.Factory.CreateDbContext())
        {
            planId = await db.RatePlans
                .Where(x => x.ResourceType == ResourceType.Ps5)
                .Select(x => x.Id)
                .SingleAsync();
        }

        var created = await fixture.Service.UpsertResourceAsync(
            new ResourceUpsertRequest(
                null,
                "PS5-3",
                "PlayStation 5 · 3",
                ResourceType.Ps5,
                ResourceSection.General,
                null,
                planId,
                true,
                null),
            owner);

        Assert.True(created.Success, created.Message);

        var snapshot = await fixture.Service.GetSnapshotAsync(owner);
        Assert.Contains(
            snapshot.Resources,
            x => x.Code == "PS5-3" &&
                 x.Type == ResourceType.Ps5 &&
                 x.RatePlanId == planId &&
                 x.IsActive);
    }

    [Fact]
    public async Task Agregar_equipo_rapido_crea_tarifa_con_el_nombre_del_equipo()
    {
        var fixture = await CreateFixtureAsync();
        await using var _ = fixture;

        var owner = await GetEmployeeIdAsync(fixture.Factory, "Dueño");

        var created = await fixture.Service.CreateResourceQuickAsync(
            new QuickResourceRequest("Xbox", ResourceType.Ps5, null, 8m),
            owner);

        Assert.True(created.Success, created.Message);

        var snapshot = await fixture.Service.GetSnapshotAsync(owner);
        var resource = snapshot.Resources.Single(x => x.Name == "Xbox");
        Assert.Equal(ResourceType.Ps5, resource.Type);
        Assert.Equal(8m, resource.PricePerHour);
        Assert.Equal("Xbox", resource.RatePlanName);
        Assert.True(resource.IsActive);
    }

    [Fact]
    public async Task Agregar_equipo_rapido_con_tarifa_existente_no_duplica_tarifas()
    {
        var fixture = await CreateFixtureAsync();
        await using var _ = fixture;

        var owner = await GetEmployeeIdAsync(fixture.Factory, "Dueño");
        int planId;
        int before;
        await using (var db = fixture.Factory.CreateDbContext())
        {
            planId = await db.RatePlans
                .Where(x => x.ResourceType == ResourceType.Billar)
                .Select(x => x.Id)
                .FirstAsync();
            before = await db.RatePlans.CountAsync(x => x.ResourceType == ResourceType.Billar);
        }

        var created = await fixture.Service.CreateResourceQuickAsync(
            new QuickResourceRequest("Billar nuevo", ResourceType.Billar, planId),
            owner);

        Assert.True(created.Success, created.Message);

        await using var check = fixture.Factory.CreateDbContext();
        Assert.Equal(
            before,
            await check.RatePlans.CountAsync(x => x.ResourceType == ResourceType.Billar));

        var snapshot = await fixture.Service.GetSnapshotAsync(owner);
        Assert.Contains(
            snapshot.Resources,
            x => x.Name == "Billar nuevo" && x.RatePlanId == planId);
    }

    [Fact]
    public async Task Eliminar_un_recurso_sin_historial_lo_borra()
    {
        var fixture = await CreateFixtureAsync();
        await using var _ = fixture;

        var owner = await GetEmployeeIdAsync(fixture.Factory, "Dueño");
        var billar = await GetResourceAsync(fixture.Factory, ResourceType.Billar);

        var deleted = await fixture.Service.DeleteResourceAsync(billar, owner);
        Assert.True(deleted.Success, deleted.Message);

        await using var db = fixture.Factory.CreateDbContext();
        Assert.Null(await db.Resources.FindAsync(billar));
    }

    [Fact]
    public async Task Eliminar_un_recurso_con_historial_lo_desactiva()
    {
        var fixture = await CreateFixtureAsync();
        await using var _ = fixture;

        var luis = await GetEmployeeIdAsync(fixture.Factory, "Luis");
        await fixture.Service.LoginAsync(luis, "1234");
        await fixture.Service.OpenShiftAsync(new OpenShiftRequest(luis, 0m));

        var billar = await GetResourceAsync(fixture.Factory, ResourceType.Billar);
        var started = await fixture.Service.StartSessionAsync(
            new StartSessionRequest(billar, SessionMode.Open, null, PaymentMethod.Cash),
            luis);
        Assert.True(started.Success, started.Message);

        fixture.Time.Advance(TimeSpan.FromMinutes(40));
        var stopped = await fixture.Service.StopSessionAsync(
            new StopSessionRequest(started.Id!.Value, PaymentMethod.Cash),
            luis);
        Assert.True(stopped.Success, stopped.Message);

        var owner = await GetEmployeeIdAsync(fixture.Factory, "Dueño");
        var deleted = await fixture.Service.DeleteResourceAsync(billar, owner);
        Assert.True(deleted.Success, deleted.Message);
        Assert.Contains("desactiv", deleted.Message);

        await using var db = fixture.Factory.CreateDbContext();
        var resource = await db.Resources.FindAsync(billar);
        Assert.NotNull(resource);
        Assert.False(resource!.IsActive);
    }

    [Fact]
    public async Task No_se_puede_eliminar_un_recurso_con_sesion_activa()
    {
        var fixture = await CreateFixtureAsync();
        await using var _ = fixture;

        var luis = await GetEmployeeIdAsync(fixture.Factory, "Luis");
        await fixture.Service.LoginAsync(luis, "1234");
        await fixture.Service.OpenShiftAsync(new OpenShiftRequest(luis, 0m));

        var billar = await GetResourceAsync(fixture.Factory, ResourceType.Billar);
        var started = await fixture.Service.StartSessionAsync(
            new StartSessionRequest(billar, SessionMode.Open, null, PaymentMethod.Cash),
            luis);
        Assert.True(started.Success, started.Message);

        var owner = await GetEmployeeIdAsync(fixture.Factory, "Dueño");
        var deleted = await fixture.Service.DeleteResourceAsync(billar, owner);
        Assert.False(deleted.Success);
        Assert.Contains("sesión activa", deleted.Message);

        await using var db = fixture.Factory.CreateDbContext();
        var resource = await db.Resources.FindAsync(billar);
        Assert.NotNull(resource);
        Assert.True(resource!.IsActive);
    }

    [Fact]
    public async Task El_duenio_puede_crear_y_eliminar_perfiles_sin_historial()
    {
        var fixture = await CreateFixtureAsync();
        await using var _ = fixture;

        var owner = await GetEmployeeIdAsync(fixture.Factory, "Dueño");

        var created = await fixture.Service.CreateEmployeeAsync("Carla", owner);
        Assert.True(created.Success, created.Message);
        Assert.NotNull(created.Id);

        var snapshot = await fixture.Service.GetSnapshotAsync(owner);
        Assert.Contains(snapshot.Employees, x => x.DisplayName == "Carla" && x.IsActive);

        var duplicate = await fixture.Service.CreateEmployeeAsync("carla", owner);
        Assert.False(duplicate.Success);

        var removed = await fixture.Service.RemoveEmployeeAsync(created.Id!.Value, owner);
        Assert.True(removed.Success, removed.Message);

        await using var db = fixture.Factory.CreateDbContext();
        Assert.False(await db.Employees.AnyAsync(x => x.Id == created.Id!.Value));
    }

    [Fact]
    public async Task Eliminar_un_perfil_con_historial_lo_desactiva_y_se_puede_reactivar()
    {
        var fixture = await CreateFixtureAsync();
        await using var _ = fixture;

        var owner = await GetEmployeeIdAsync(fixture.Factory, "Dueño");
        var created = await fixture.Service.CreateEmployeeAsync("Carla", owner);
        Assert.True(created.Success, created.Message);

        await using (var db = fixture.Factory.CreateDbContext())
        {
            db.Shifts.Add(new Shift
            {
                EmployeeId = created.Id!.Value,
                OpenedAt = DateTimeOffset.UtcNow.AddHours(-2),
                ClosedAt = DateTimeOffset.UtcNow.AddHours(-1),
                OpeningCash = 0m,
                Status = ShiftStatus.Closed,
            });
            await db.SaveChangesAsync();
        }

        var removed = await fixture.Service.RemoveEmployeeAsync(created.Id!.Value, owner);
        Assert.True(removed.Success, removed.Message);
        Assert.Contains("desactiv", removed.Message);

        var snapshot = await fixture.Service.GetSnapshotAsync(owner);
        Assert.False(snapshot.Employees.Single(x => x.DisplayName == "Carla").IsActive);

        var reactivated = await fixture.Service.ReactivateEmployeeAsync(created.Id!.Value, owner);
        Assert.True(reactivated.Success, reactivated.Message);

        var after = await fixture.Service.GetSnapshotAsync(owner);
        Assert.True(after.Employees.Single(x => x.DisplayName == "Carla").IsActive);
    }

    [Fact]
    public async Task El_empleado_puede_ponerle_foto_a_su_perfil_y_el_duenio_cambiar_el_nombre()
    {
        var dataDir = Path.Combine(
            Path.GetTempPath(),
            "cybercafe-tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dataDir);
        var sourcePath = Path.Combine(dataDir, "foto.png");
        await File.WriteAllBytesAsync(sourcePath, OnePixelPng);

        try
        {
            var fixture = await CreateFixtureAsync(new ProductImageStore(dataDir));
            await using var _ = fixture;

            var owner = await GetEmployeeIdAsync(fixture.Factory, "Dueño");
            var created = await fixture.Service.CreateEmployeeAsync("Carla", owner);
            Assert.True(created.Success, created.Message);
            var carla = created.Id!.Value;

            var withPhoto = await fixture.Service.UpdateEmployeeProfileAsync(
                new EmployeeProfileUpdateRequest(carla, "Carla", sourcePath),
                carla);
            Assert.True(withPhoto.Success, withPhoto.Message);

            var snapshot = await fixture.Service.GetSnapshotAsync(carla);
            var employee = snapshot.Employees.Single(x => x.Id == carla);
            Assert.StartsWith(
                $"{ProductImageStore.RelativeFolder}/",
                employee.PhotoSource!);
            Assert.Equal(employee.PhotoSource, snapshot.CurrentEmployee?.PhotoSource);

            var storedPath = Path.Combine(
                dataDir,
                employee.PhotoSource!.Replace('/', Path.DirectorySeparatorChar));
            Assert.True(File.Exists(storedPath));

            var renamedByOwner = await fixture.Service.UpdateEmployeeProfileAsync(
                new EmployeeProfileUpdateRequest(carla, "Carla Foto", employee.PhotoSource),
                owner);
            Assert.True(renamedByOwner.Success, renamedByOwner.Message);

            var afterRename = await fixture.Service.GetSnapshotAsync(carla);
            Assert.Equal("Carla Foto", afterRename.CurrentEmployee!.DisplayName);

            var renamedByStaff = await fixture.Service.UpdateEmployeeProfileAsync(
                new EmployeeProfileUpdateRequest(carla, "Otro Nombre", employee.PhotoSource),
                carla);
            Assert.False(renamedByStaff.Success);
            Assert.Contains("dueño", renamedByStaff.Message);

            var otherProfile = await fixture.Service.UpdateEmployeeProfileAsync(
                new EmployeeProfileUpdateRequest(owner, "Dueño", sourcePath),
                carla);
            Assert.False(otherProfile.Success);
            Assert.Contains("otra persona", otherProfile.Message);
        }
        finally
        {
            if (Directory.Exists(dataDir))
            {
                Directory.Delete(dataDir, recursive: true);
            }
        }
    }

    [Fact]
    public async Task Eliminar_definitivamente_borra_el_perfil_y_su_historial()
    {
        var fixture = await CreateFixtureAsync();
        await using var _ = fixture;

        var owner = await GetEmployeeIdAsync(fixture.Factory, "Dueño");
        var created = await fixture.Service.CreateEmployeeAsync("Carla", owner);
        Assert.True(created.Success, created.Message);

        await using (var db = fixture.Factory.CreateDbContext())
        {
            var shift = new Shift
            {
                EmployeeId = created.Id!.Value,
                OpenedAt = DateTimeOffset.UtcNow.AddHours(-2),
                ClosedAt = DateTimeOffset.UtcNow.AddHours(-1),
                OpeningCash = 0m,
                Status = ShiftStatus.Closed,
            };
            db.Shifts.Add(shift);
            await db.SaveChangesAsync();

            db.Sales.Add(new Sale
            {
                ShiftId = shift.Id,
                EmployeeId = created.Id.Value,
                Description = "Prueba",
                Total = 5m,
                UnitPrice = 5m,
            });
            db.CashMovements.Add(new CashMovement
            {
                ShiftId = shift.Id,
                EmployeeId = created.Id.Value,
                Type = CashMovementType.Income,
                Amount = 5m,
                Description = "Prueba",
            });
            await db.SaveChangesAsync();
        }

        var purged = await fixture.Service.PurgeEmployeeAsync(created.Id.Value, owner);
        Assert.True(purged.Success, purged.Message);
        Assert.Contains("definitivamente", purged.Message);

        await using var check = fixture.Factory.CreateDbContext();
        Assert.False(await check.Employees.AnyAsync(x => x.Id == created.Id!.Value));
        Assert.False(await check.Shifts.AnyAsync(x => x.EmployeeId == created.Id.Value));
        Assert.False(await check.Sales.AnyAsync(x => x.EmployeeId == created.Id.Value));
        Assert.False(await check.CashMovements.AnyAsync(x => x.EmployeeId == created.Id.Value));
    }

    [Fact]
    public async Task Solo_el_duenio_gestiona_perfiles_y_no_se_puede_borrar_a_si_mismo()
    {
        var fixture = await CreateFixtureAsync();
        await using var _ = fixture;

        var owner = await GetEmployeeIdAsync(fixture.Factory, "Dueño");
        var luis = await GetEmployeeIdAsync(fixture.Factory, "Luis");

        var byStaff = await fixture.Service.CreateEmployeeAsync("Carla", luis);
        Assert.False(byStaff.Success);

        var ownerDelete = await fixture.Service.RemoveEmployeeAsync(owner, owner);
        Assert.False(ownerDelete.Success);
        Assert.Contains("dueño", ownerDelete.Message);

        var ownerPurge = await fixture.Service.PurgeEmployeeAsync(owner, owner);
        Assert.False(ownerPurge.Success);
        Assert.Contains("dueño", ownerPurge.Message);

        var staffDelete = await fixture.Service.RemoveEmployeeAsync(luis, luis);
        Assert.False(staffDelete.Success);

        var staffPurge = await fixture.Service.PurgeEmployeeAsync(luis, luis);
        Assert.False(staffPurge.Success);
    }

    [Fact]
    public async Task Vendi_cuenta_unidades_y_la_anulacion_con_motivo_descuenta_la_caja()
    {
        var fixture = await CreateFixtureAsync();
        await using var _ = fixture;

        var owner = await GetEmployeeIdAsync(fixture.Factory, "Dueño");
        var opened = await fixture.Service.OpenShiftAsync(new OpenShiftRequest(owner, 100m));
        Assert.True(opened.Success, opened.Message);

        var before = await fixture.Service.GetSnapshotAsync(owner);
        var soda = before.Products.Single(x => x.Name == "Soda 350 ml");
        Assert.Equal(0, soda.SoldInShift);

        // La tabla marca una X por clic: 13 ventas de una unidad, con su Id.
        var saleIds = new List<int>();
        for (var i = 0; i < 13; i++)
        {
            var sold = await fixture.Service.SellProductsAsync(
                new ProductSaleRequest([new ProductSaleLine(soda.Id, 1)], PaymentMethod.Cash),
                owner);
            Assert.True(sold.Success, sold.Message);
            Assert.NotNull(sold.Id);
            saleIds.Add(sold.Id!.Value);
        }

        var afterSale = await fixture.Service.GetSnapshotAsync(owner);
        Assert.Equal(13, afterSale.Products.Single(x => x.Id == soda.Id).SoldInShift);
        Assert.Equal(13, afterSale.Products.Single(x => x.Id == soda.Id).SalesInShift!.Count);
        Assert.Equal(39m, afterSale.CurrentShift!.ProductSales);
        Assert.Equal(139m, afterSale.CurrentShift.ExpectedCash);

        var voided = await fixture.Service.VoidProductSaleAsync(
            new ProductVoidRequest(soda.Id, 1, "estaba vencido", saleIds[5]),
            owner);
        Assert.True(voided.Success, voided.Message);
        Assert.Contains("estaba vencido", voided.Message);

        var afterVoid = await fixture.Service.GetSnapshotAsync(owner);
        var remaining = afterVoid.Products.Single(x => x.Id == soda.Id);
        Assert.Equal(12, remaining.SoldInShift);
        Assert.Equal(12, remaining.SalesInShift!.Count);
        Assert.DoesNotContain(remaining.SalesInShift, x => x.SaleId == saleIds[5]);
        Assert.Equal(36m, afterVoid.CurrentShift!.ProductSales);
        Assert.Equal(136m, afterVoid.CurrentShift.ExpectedCash);

        await using var db = fixture.Factory.CreateDbContext();
        Assert.True(await db.Sales.AnyAsync(x =>
            x.ProductId == soda.Id && x.IsVoided && x.VoidReason == "estaba vencido"));
        Assert.Equal(36, (await db.Products.SingleAsync(x => x.Id == soda.Id)).Stock);
    }

    [Fact]
    public async Task Anular_venta_sin_motivo_o_con_mas_unidades_de_las_vendidas_falla()
    {
        var fixture = await CreateFixtureAsync();
        await using var _ = fixture;

        var owner = await GetEmployeeIdAsync(fixture.Factory, "Dueño");
        await fixture.Service.OpenShiftAsync(new OpenShiftRequest(owner, 0m));

        var snapshot = await fixture.Service.GetSnapshotAsync(owner);
        var water = snapshot.Products.Single(x => x.Name == "Agua 600 ml");

        var noReason = await fixture.Service.VoidProductSaleAsync(
            new ProductVoidRequest(water.Id, 1, "   "),
            owner);
        Assert.False(noReason.Success);

        var tooMany = await fixture.Service.VoidProductSaleAsync(
            new ProductVoidRequest(water.Id, 1, "prueba"),
            owner);
        Assert.False(tooMany.Success);
    }

    [Fact]
    public async Task Personal_cancela_sesion_libre_dentro_de_los_primeros_5_minutos()
    {
        var fixture = await CreateFixtureAsync();
        await using var _ = fixture;

        var luis = await GetEmployeeIdAsync(fixture.Factory, "Luis");
        await fixture.Service.LoginAsync(luis, "1234");
        await fixture.Service.OpenShiftAsync(new OpenShiftRequest(luis, 0m));

        var billar = await GetResourceAsync(fixture.Factory, ResourceType.Billar);
        var started = await fixture.Service.StartSessionAsync(
            new StartSessionRequest(billar, SessionMode.Open, null, PaymentMethod.Cash),
            luis);
        Assert.True(started.Success, started.Message);

        fixture.Time.Advance(TimeSpan.FromMinutes(2));

        var cancelled = await fixture.Service.CancelSessionAsync(
            started.Id!.Value,
            luis,
            "Se fue de urgencia");
        Assert.True(cancelled.Success, cancelled.Message);

        await using var db = fixture.Factory.CreateDbContext();
        var session = await db.Sessions.SingleAsync(x => x.Id == started.Id!.Value);
        Assert.Equal(SessionStatus.Cancelled, session.Status);
        Assert.Equal("Se fue de urgencia", session.EndReason);

        var snapshot = await fixture.Service.GetSnapshotAsync(luis);
        Assert.Equal(0m, snapshot.CurrentShift!.SessionSales);
    }

    [Fact]
    public async Task Sesion_libre_no_se_puede_cancelar_despues_de_5_minutos()
    {
        var fixture = await CreateFixtureAsync();
        await using var _ = fixture;

        var luis = await GetEmployeeIdAsync(fixture.Factory, "Luis");
        await fixture.Service.LoginAsync(luis, "1234");
        await fixture.Service.OpenShiftAsync(new OpenShiftRequest(luis, 0m));

        var billar = await GetResourceAsync(fixture.Factory, ResourceType.Billar);
        var started = await fixture.Service.StartSessionAsync(
            new StartSessionRequest(billar, SessionMode.Open, null, PaymentMethod.Cash),
            luis);
        Assert.True(started.Success, started.Message);

        fixture.Time.Advance(TimeSpan.FromMinutes(5));

        var cancelled = await fixture.Service.CancelSessionAsync(
            started.Id!.Value,
            luis,
            "Intento tardío");
        Assert.False(cancelled.Success);
        Assert.Contains("5 minutos", cancelled.Message);

        await using var db = fixture.Factory.CreateDbContext();
        var session = await db.Sessions.SingleAsync(x => x.Id == started.Id!.Value);
        Assert.Equal(SessionStatus.Active, session.Status);
    }

    [Fact]
    public async Task Sesion_prepago_se_puede_cancelar_dentro_de_los_primeros_5_minutos()
    {
        var fixture = await CreateFixtureAsync();
        await using var _ = fixture;

        var luis = await GetEmployeeIdAsync(fixture.Factory, "Luis");
        await fixture.Service.LoginAsync(luis, "1234");
        await fixture.Service.OpenShiftAsync(new OpenShiftRequest(luis, 0m));

        var billar = await GetResourceAsync(fixture.Factory, ResourceType.Billar);
        var started = await fixture.Service.StartSessionAsync(
            new StartSessionRequest(billar, SessionMode.Prepaid, 60, PaymentMethod.Cash),
            luis);
        Assert.True(started.Success, started.Message);

        fixture.Time.Advance(TimeSpan.FromMinutes(1));

        var cancelled = await fixture.Service.CancelSessionAsync(
            started.Id!.Value,
            luis,
            "Cliente se arrepintió");
        Assert.True(cancelled.Success, cancelled.Message);

        await using var db = fixture.Factory.CreateDbContext();
        var session = await db.Sessions.SingleAsync(x => x.Id == started.Id!.Value);
        Assert.Equal(SessionStatus.Cancelled, session.Status);
        Assert.Equal("Cliente se arrepintió", session.EndReason);

        var snapshot = await fixture.Service.GetSnapshotAsync(luis);
        Assert.Equal(0m, snapshot.CurrentShift!.SessionSales);
    }

    [Fact]
    public async Task Sesion_prepago_no_se_puede_cancelar_despues_de_5_minutos()
    {
        var fixture = await CreateFixtureAsync();
        await using var _ = fixture;

        var luis = await GetEmployeeIdAsync(fixture.Factory, "Luis");
        await fixture.Service.LoginAsync(luis, "1234");
        await fixture.Service.OpenShiftAsync(new OpenShiftRequest(luis, 0m));

        var billar = await GetResourceAsync(fixture.Factory, ResourceType.Billar);
        var started = await fixture.Service.StartSessionAsync(
            new StartSessionRequest(billar, SessionMode.Prepaid, 60, PaymentMethod.Cash),
            luis);
        Assert.True(started.Success, started.Message);

        fixture.Time.Advance(TimeSpan.FromMinutes(5));

        var cancelled = await fixture.Service.CancelSessionAsync(
            started.Id!.Value,
            luis,
            "Intento tardío");
        Assert.False(cancelled.Success);
        Assert.Contains("5 minutos", cancelled.Message);

        await using var db = fixture.Factory.CreateDbContext();
        var session = await db.Sessions.SingleAsync(x => x.Id == started.Id!.Value);
        Assert.Equal(SessionStatus.Active, session.Status);
    }

    [Fact]
    public async Task Otro_perfil_cancela_una_sesion_aunque_haya_otras_activas()
    {
        var fixture = await CreateFixtureAsync();
        await using var _ = fixture;

        var luis = await GetEmployeeIdAsync(fixture.Factory, "Luis");
        await fixture.Service.LoginAsync(luis, "1234");
        await fixture.Service.OpenShiftAsync(new OpenShiftRequest(luis, 0m));

        var andres = await GetEmployeeIdAsync(fixture.Factory, "Andres");
        await fixture.Service.LoginAsync(andres, "1234");
        await fixture.Service.OpenShiftAsync(new OpenShiftRequest(andres, 0m));

        var billar = await GetResourceAsync(fixture.Factory, ResourceType.Billar);
        var consola = await GetResourceAsync(fixture.Factory, ResourceType.Ps5);
        var billarSession = await fixture.Service.StartSessionAsync(
            new StartSessionRequest(billar, SessionMode.Open, null, PaymentMethod.Cash),
            luis);
        Assert.True(billarSession.Success, billarSession.Message);
        var consolaSession = await fixture.Service.StartSessionAsync(
            new StartSessionRequest(consola, SessionMode.Open, null, PaymentMethod.Cash),
            luis);
        Assert.True(consolaSession.Success, consolaSession.Message);

        fixture.Time.Advance(TimeSpan.FromMinutes(2));

        var cancelled = await fixture.Service.CancelSessionAsync(
            billarSession.Id!.Value,
            andres,
            "Cancelada por otro perfil");
        Assert.True(cancelled.Success, cancelled.Message);

        await using var db = fixture.Factory.CreateDbContext();
        Assert.Equal(
            SessionStatus.Cancelled,
            (await db.Sessions.SingleAsync(x => x.Id == billarSession.Id!.Value)).Status);
        Assert.Equal(
            SessionStatus.Active,
            (await db.Sessions.SingleAsync(x => x.Id == consolaSession.Id!.Value)).Status);
    }

    [Fact]
    public async Task El_snapshot_del_turno_incluye_desglose_por_tipo_e_historial()
    {
        var fixture = await CreateFixtureAsync();
        await using var _ = fixture;

        var luis = await GetEmployeeIdAsync(fixture.Factory, "Luis");
        await fixture.Service.LoginAsync(luis, "1234");
        await fixture.Service.OpenShiftAsync(new OpenShiftRequest(luis, 0m));

        var billar = await GetResourceAsync(fixture.Factory, ResourceType.Billar);
        var consola = await GetResourceAsync(fixture.Factory, ResourceType.Ps5);
        var billarSession = await fixture.Service.StartSessionAsync(
            new StartSessionRequest(billar, SessionMode.Open, null, PaymentMethod.Cash),
            luis);
        Assert.True(billarSession.Success, billarSession.Message);
        var consolaSession = await fixture.Service.StartSessionAsync(
            new StartSessionRequest(consola, SessionMode.Open, null, PaymentMethod.Cash),
            luis);
        Assert.True(consolaSession.Success, consolaSession.Message);

        fixture.Time.Advance(TimeSpan.FromMinutes(65));

        var stoppedBillar = await fixture.Service.StopSessionAsync(
            new StopSessionRequest(billarSession.Id!.Value, PaymentMethod.Cash),
            luis);
        Assert.True(stoppedBillar.Success, stoppedBillar.Message);
        var stoppedConsola = await fixture.Service.StopSessionAsync(
            new StopSessionRequest(consolaSession.Id!.Value, PaymentMethod.Cash),
            luis);
        Assert.True(stoppedConsola.Success, stoppedConsola.Message);

        var agentKey = await GetAgentKeyAsync(fixture.Factory);
        var registration = await fixture.Service.RegisterAgentAsync(
            new AgentRegistration("PC-01", agentKey, "TEST-PC", "192.168.1.101", "1.0.0", "Windows"),
            "conn-detalle",
            "192.168.1.101");
        Assert.True(registration.Success, registration.Message);
        var pc = await GetResourceAsync(fixture.Factory, ResourceType.Pc);
        var pcSession = await fixture.Service.StartSessionAsync(
            new StartSessionRequest(pc, SessionMode.Prepaid, 60, PaymentMethod.Cash),
            luis);
        Assert.True(pcSession.Success, pcSession.Message);

        var snapshot = await fixture.Service.GetSnapshotAsync(luis);
        var detail = snapshot.CurrentShiftDetail;
        Assert.NotNull(detail);
        Assert.True(detail.SessionSalesPc > 0m);
        Assert.True(detail.SessionSalesBillar > 0m);
        Assert.True(detail.SessionSalesConsolas > 0m);
        Assert.Equal(
            snapshot.CurrentShift!.SessionSales,
            detail.SessionSalesPc + detail.SessionSalesBillar + detail.SessionSalesConsolas);

        Assert.Contains(detail.Sessions, s => s.Type == ResourceType.Billar && s.EndedAt is not null);
        Assert.Contains(detail.Sessions, s => s.Type == ResourceType.Pc && s.Amount > 0m);
        Assert.Contains(detail.Activities, a => a.Kind == "Venta" && a.Title.Contains("PC"));
        Assert.Contains(detail.Activities, a => a.Kind == "Venta" && a.Title.Contains("Billar"));
    }

    [Fact]
    public async Task El_personal_anota_el_conteo_inicial_de_productos_al_abrir_turno()
    {
        var fixture = await CreateFixtureAsync();
        await using var _ = fixture;

        var luis = await GetEmployeeIdAsync(fixture.Factory, "Luis");
        var before = await fixture.Service.GetSnapshotAsync(luis);
        var cerveza = before.Products.Single(x => x.Name == "Cerveza");
        var refresco = before.Products.Single(x => x.Name == "Jugo / refresco");

        var opened = await fixture.Service.OpenShiftAsync(new OpenShiftRequest(
            luis,
            150m,
            [
                new ProductCountLine(cerveza.Id, 10),
                new ProductCountLine(refresco.Id, 15),
            ]));
        Assert.True(opened.Success, opened.Message);

        var snapshot = await fixture.Service.GetSnapshotAsync(luis);
        Assert.Equal(150m, snapshot.CurrentShift!.OpeningCash);
        var counts = snapshot.CurrentShiftDetail!.InitialProductCounts;
        Assert.Equal(2, counts.Count);
        Assert.Contains(counts, x =>
            x.ProductId == cerveza.Id && x.ProductName == cerveza.Name && x.Quantity == 10);
        Assert.Contains(counts, x =>
            x.ProductId == refresco.Id && x.ProductName == refresco.Name && x.Quantity == 15);

        // La cantidad anotada por el empleado queda como cantidad real del producto.
        Assert.Equal(10, snapshot.Products.Single(x => x.Id == cerveza.Id).Stock);
        Assert.Equal(15, snapshot.Products.Single(x => x.Id == refresco.Id).Stock);
        // Los productos que no se contaron conservan su cantidad.
        Assert.Equal(48, snapshot.Products.Single(x => x.Name == "Soda 350 ml").Stock);

        await using var db = fixture.Factory.CreateDbContext();
        var shift = await db.Shifts.SingleAsync(x => x.Id == snapshot.CurrentShift.ShiftId);
        Assert.Contains($"\"ProductId\":{cerveza.Id}", shift.InitialProductCounts);
        Assert.Contains($"\"Quantity\":10", shift.InitialProductCounts);
    }

    [Fact]
    public async Task El_conteo_del_personal_reduce_y_aumenta_la_cantidad_real_de_los_productos()
    {
        var fixture = await CreateFixtureAsync();
        await using var _ = fixture;

        var luis = await GetEmployeeIdAsync(fixture.Factory, "Luis");
        var before = await fixture.Service.GetSnapshotAsync(luis);
        var cerveza = before.Products.Single(x => x.Name == "Cerveza");
        var galletas = before.Products.Single(x => x.Name == "Galletas");
        var cubata = before.Products.Single(x => x.Name == "Cubata");

        var opened = await fixture.Service.OpenShiftAsync(new OpenShiftRequest(
            luis,
            100m,
            [
                new ProductCountLine(cerveza.Id, 0),
                new ProductCountLine(galletas.Id, 55),
            ]));
        Assert.True(opened.Success, opened.Message);

        var after = await fixture.Service.GetSnapshotAsync(luis);
        Assert.Equal(0, after.Products.Single(x => x.Id == cerveza.Id).Stock);
        Assert.Equal(55, after.Products.Single(x => x.Id == galletas.Id).Stock);
        // Un producto sin control de inventario no se toca si el empleado no lo cuenta.
        Assert.Null(after.Products.Single(x => x.Id == cubata.Id).Stock);

        // En el turno se registran las cantidades mayores que 0; el 0 sí actualiza el stock.
        var counts = after.CurrentShiftDetail!.InitialProductCounts;
        Assert.DoesNotContain(counts, x => x.ProductId == cerveza.Id);
        Assert.Contains(counts, x => x.ProductId == galletas.Id && x.Quantity == 55);
    }

    [Fact]
    public async Task Al_cerrar_turno_los_productos_vuelven_a_la_cantidad_predeterminada_del_dueno()
    {
        var fixture = await CreateFixtureAsync();
        await using var _ = fixture;

        var owner = await GetEmployeeIdAsync(fixture.Factory, "Dueño");
        var luis = await GetEmployeeIdAsync(fixture.Factory, "Luis");
        var before = await fixture.Service.GetSnapshotAsync(owner);
        var galletas = before.Products.Single(x => x.Name == "Galletas");
        Assert.Equal(40, galletas.Stock);

        // El dueño define la cantidad predeterminada.
        var saved = await fixture.Service.UpsertProductAsync(new ProductUpsertRequest(
            galletas.Id,
            galletas.Name,
            galletas.Category,
            galletas.Price,
            10,
            galletas.IsActive,
            galletas.ImageSource), owner);
        Assert.True(saved.Success, saved.Message);

        // Empleado 1 abre turno, vende 5 y deja el stock en 5.
        var opened = await fixture.Service.OpenShiftAsync(new OpenShiftRequest(luis, 100m));
        Assert.True(opened.Success, opened.Message);

        var sale = await fixture.Service.SellProductsAsync(
            new ProductSaleRequest(
                [new ProductSaleLine(galletas.Id, 5)],
                PaymentMethod.Cash),
            luis);
        Assert.True(sale.Success, sale.Message);

        var mid = await fixture.Service.GetSnapshotAsync(luis);
        Assert.Equal(5, mid.Products.Single(x => x.Id == galletas.Id).Stock);

        // Al cerrar el turno, vuelve al número del dueño.
        var shiftId = mid.CurrentShift!.ShiftId;
        var closed = await fixture.Service.CloseShiftAsync(new CloseShiftRequest(shiftId, 0m), luis);
        Assert.True(closed.Success, closed.Message);

        var afterClose = await fixture.Service.GetSnapshotAsync(owner);
        Assert.Equal(10, afterClose.Products.Single(x => x.Id == galletas.Id).Stock);

        // Empleado 2 abre turno y debe ver la cantidad predeterminada del dueño.
        var opened2 = await fixture.Service.OpenShiftAsync(new OpenShiftRequest(luis, 100m));
        Assert.True(opened2.Success, opened2.Message);
        var nextShift = await fixture.Service.GetSnapshotAsync(luis);
        Assert.Equal(10, nextShift.Products.Single(x => x.Id == galletas.Id).Stock);
    }

    [Fact]
    public async Task El_dueno_no_registra_conteo_inicial_de_productos()
    {
        var fixture = await CreateFixtureAsync();
        await using var _ = fixture;

        var owner = await GetEmployeeIdAsync(fixture.Factory, "Dueño");
        var before = await fixture.Service.GetSnapshotAsync(owner);
        var cerveza = before.Products.Single(x => x.Name == "Cerveza");

        var opened = await fixture.Service.OpenShiftAsync(new OpenShiftRequest(
            owner,
            100m,
            [new ProductCountLine(cerveza.Id, 10)]));
        Assert.True(opened.Success, opened.Message);

        var snapshot = await fixture.Service.GetSnapshotAsync(owner);
        Assert.Empty(snapshot.CurrentShiftDetail!.InitialProductCounts);
        // El dueño no modifica la cantidad del producto al abrir su turno.
        Assert.Equal(
            before.Products.Single(x => x.Id == cerveza.Id).Stock,
            snapshot.Products.Single(x => x.Id == cerveza.Id).Stock);

        await using var db = fixture.Factory.CreateDbContext();
        var shift = await db.Shifts.SingleAsync(x => x.Id == snapshot.CurrentShift!.ShiftId);
        Assert.Null(shift.InitialProductCounts);
    }

    [Fact]
    public async Task Solo_el_dueno_cambia_el_mantenimiento_desde_la_central()
    {
        var fixture = await CreateFixtureAsync();
        await using var _ = fixture;

        var luis = await GetEmployeeIdAsync(fixture.Factory, "Luis");
        var owner = await GetEmployeeIdAsync(fixture.Factory, "Dueño");
        var pc = await GetResourceAsync(fixture.Factory, ResourceType.Pc);

        var staffUnlock = await fixture.Service.SetMaintenanceAsync(pc, true, luis);
        Assert.False(staffUnlock.Success);
        Assert.Contains("Solo el dueño", staffUnlock.Message);

        var staffLock = await fixture.Service.SetMaintenanceAsync(pc, false, luis);
        Assert.False(staffLock.Success);
        Assert.Contains("Solo el dueño", staffLock.Message);

        var agentKey = await GetAgentKeyAsync(fixture.Factory);
        var registration = await fixture.Service.RegisterAgentAsync(
            new AgentRegistration("PC-01", agentKey, "TEST-PC", "192.168.1.101", "1.0.0", "Windows"),
            "conn-test",
            "192.168.1.101");
        Assert.True(registration.Success, registration.Message);

        var ownerUnlock = await fixture.Service.SetMaintenanceAsync(pc, true, owner);
        Assert.True(ownerUnlock.Success, ownerUnlock.Message);
    }

    [Fact]
    public async Task Conteo_inicial_con_cantidad_negativa_o_producto_inexistente_falla()
    {
        var fixture = await CreateFixtureAsync();
        await using var _ = fixture;

        var luis = await GetEmployeeIdAsync(fixture.Factory, "Luis");
        var before = await fixture.Service.GetSnapshotAsync(luis);
        var cerveza = before.Products.Single(x => x.Name == "Cerveza");

        var negativo = await fixture.Service.OpenShiftAsync(new OpenShiftRequest(
            luis,
            100m,
            [new ProductCountLine(cerveza.Id, -1)]));
        Assert.False(negativo.Success);
        Assert.Contains("negativas", negativo.Message, StringComparison.OrdinalIgnoreCase);

        var inexistente = await fixture.Service.OpenShiftAsync(new OpenShiftRequest(
            luis,
            100m,
            [new ProductCountLine(99999, 5)]));
        Assert.False(inexistente.Success);
        Assert.Contains("disponible", inexistente.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Venta_de_otro_servicio_se_suma_al_resumen_y_aparece_en_el_historial()
    {
        var fixture = await CreateFixtureAsync();
        await using var _ = fixture;

        var luis = await GetEmployeeIdAsync(fixture.Factory, "Luis");
        var opened = await fixture.Service.OpenShiftAsync(new OpenShiftRequest(luis, 100m));
        Assert.True(opened.Success, opened.Message);

        var impresion = await fixture.Service.AddOtherServiceSaleAsync(
            new OtherServiceSaleRequest("Impresión de documentos", 12m, PaymentMethod.Cash),
            luis);
        Assert.True(impresion.Success, impresion.Message);

        var copias = await fixture.Service.AddOtherServiceSaleAsync(
            new OtherServiceSaleRequest("Fotocopias", 5m, PaymentMethod.Qr),
            luis);
        Assert.True(copias.Success, copias.Message);

        var snapshot = await fixture.Service.GetSnapshotAsync(luis);
        var shift = snapshot.CurrentShift!;
        Assert.Equal(17m, shift.ManualSales);
        Assert.Equal(17m, shift.TotalSales);
        Assert.Equal(12m, shift.CashSales);
        Assert.Equal(5m, shift.QrSales);
        Assert.Equal(112m, shift.ExpectedCash);
        Assert.Contains(snapshot.CurrentShiftDetail!.Activities, a =>
            a.Title == "Impresión de documentos"
            && a.Kind == "Otro servicio"
            && a.ResourceType is null
            && a.Detail.Contains("efectivo"));
        Assert.Contains(snapshot.CurrentShiftDetail.Activities, a =>
            a.Title == "Fotocopias" && a.Detail.Contains("QR"));
    }

    [Fact]
    public async Task Venta_de_otro_servicio_sin_turno_o_con_datos_invalidos_falla()
    {
        var fixture = await CreateFixtureAsync();
        await using var _ = fixture;

        var luis = await GetEmployeeIdAsync(fixture.Factory, "Luis");

        var sinTurno = await fixture.Service.AddOtherServiceSaleAsync(
            new OtherServiceSaleRequest("Impresión", 5m, PaymentMethod.Cash),
            luis);
        Assert.False(sinTurno.Success);
        Assert.Contains("turno", sinTurno.Message, StringComparison.OrdinalIgnoreCase);

        await fixture.Service.OpenShiftAsync(new OpenShiftRequest(luis, 0m));

        var sinConcepto = await fixture.Service.AddOtherServiceSaleAsync(
            new OtherServiceSaleRequest("   ", 5m, PaymentMethod.Cash),
            luis);
        Assert.False(sinConcepto.Success);

        var montoCero = await fixture.Service.AddOtherServiceSaleAsync(
            new OtherServiceSaleRequest("Impresión", 0m, PaymentMethod.Cash),
            luis);
        Assert.False(montoCero.Success);
    }

    [Fact]
    public async Task Prepago_activo_se_traspasa_y_el_extra_se_cobra_en_el_turno_nuevo()
    {
        var fixture = await CreateFixtureAsync();
        await using var _ = fixture;

        var luis = await GetEmployeeIdAsync(fixture.Factory, "Luis");
        var andres = await GetEmployeeIdAsync(fixture.Factory, "Andres");

        await fixture.Service.OpenShiftAsync(new OpenShiftRequest(luis, 100m));
        var agentKey = await GetAgentKeyAsync(fixture.Factory);
        var pc = await GetResourceAsync(fixture.Factory, ResourceType.Pc);
        var registration = await fixture.Service.RegisterAgentAsync(
            new AgentRegistration("PC-01", agentKey, "TEST-PC", "192.168.1.101", "1.0.0", "Windows"),
            "conn-prepago-traspaso",
            "192.168.1.101");
        Assert.True(registration.Success, registration.Message);

        var started = await fixture.Service.StartSessionAsync(
            new StartSessionRequest(pc, SessionMode.Prepaid, 60, PaymentMethod.Cash),
            luis);
        Assert.True(started.Success, started.Message);

        var oldShiftId = (await fixture.Service.GetSnapshotAsync(luis)).CurrentShift!.ShiftId;
        var closed = await fixture.Service.CloseShiftAsync(
            new CloseShiftRequest(oldShiftId, 104m),
            luis);
        Assert.True(closed.Success, closed.Message);

        var opened = await fixture.Service.OpenShiftAsync(new OpenShiftRequest(andres, 50m));
        Assert.True(opened.Success, opened.Message);

        fixture.Time.Advance(TimeSpan.FromMinutes(70));
        var stopped = await fixture.Service.StopSessionAsync(
            new StopSessionRequest(started.Id!.Value, PaymentMethod.Qr),
            andres);
        Assert.True(stopped.Success, stopped.Message);

        var final = await fixture.Service.GetSnapshotAsync(andres);
        Assert.NotNull(final.CurrentShift);
        Assert.Equal(2m, final.CurrentShift!.QrSales);
        Assert.Equal(0m, final.CurrentShift.CashSales);

        var oldDetail = await fixture.Service.GetShiftDetailAsync(oldShiftId);
        Assert.NotNull(oldDetail);
        Assert.Contains(oldDetail!.Activities, a => a.Amount == 4m);
    }

    [Fact]
    public async Task Cerrar_turno_con_sesion_activa_la_traspasa_al_siguiente_turno()
    {
        var fixture = await CreateFixtureAsync();
        await using var _ = fixture;

        var luis = await GetEmployeeIdAsync(fixture.Factory, "Luis");
        var andres = await GetEmployeeIdAsync(fixture.Factory, "Andres");

        await fixture.Service.OpenShiftAsync(new OpenShiftRequest(luis, 100m));
        var billar = await GetResourceAsync(fixture.Factory, ResourceType.Billar);
        var started = await fixture.Service.StartSessionAsync(
            new StartSessionRequest(billar, SessionMode.Open, null, PaymentMethod.Cash),
            luis);
        Assert.True(started.Success, started.Message);

        var oldShiftId = (await fixture.Service.GetSnapshotAsync(luis)).CurrentShift!.ShiftId;
        var closed = await fixture.Service.CloseShiftAsync(
            new CloseShiftRequest(oldShiftId, 100m),
            luis);
        Assert.True(closed.Success, closed.Message);
        Assert.Contains("sesión sigue activa", closed.Message);

        var afterClose = await fixture.Service.GetSnapshotAsync(andres);
        var resourceAfterClose = afterClose.Resources.Single(x => x.Id == billar);
        Assert.Equal(started.Id, resourceAfterClose.SessionId);
        Assert.Equal("Luis", resourceAfterClose.EmployeeName);

        var opened = await fixture.Service.OpenShiftAsync(new OpenShiftRequest(andres, 50m));
        Assert.True(opened.Success, opened.Message);
        Assert.Contains("Se traspasó 1 sesión activa", opened.Message);

        var afterOpen = await fixture.Service.GetSnapshotAsync(andres);
        Assert.Equal("Andres", afterOpen.Resources.Single(x => x.Id == billar).EmployeeName);

        fixture.Time.Advance(TimeSpan.FromMinutes(30));
        var stopped = await fixture.Service.StopSessionAsync(
            new StopSessionRequest(started.Id!.Value, PaymentMethod.Cash),
            andres);
        Assert.True(stopped.Success, stopped.Message);

        var final = await fixture.Service.GetSnapshotAsync(andres);
        Assert.NotNull(final.CurrentShift);
        Assert.Equal(andres, final.CurrentShift!.EmployeeId);
        Assert.True(final.CurrentShift.SessionSales > 0m);
    }

    [Fact]
    public async Task El_historial_de_un_turno_cerrado_se_puede_consultar_para_el_pdf()
    {
        var fixture = await CreateFixtureAsync();
        await using var _ = fixture;

        var luis = await GetEmployeeIdAsync(fixture.Factory, "Luis");
        var opened = await fixture.Service.OpenShiftAsync(new OpenShiftRequest(luis, 50m));
        Assert.True(opened.Success, opened.Message);

        var snapshot = await fixture.Service.GetSnapshotAsync(luis);
        var shiftId = snapshot.CurrentShift!.ShiftId;
        var sale = await fixture.Service.AddOtherServiceSaleAsync(
            new OtherServiceSaleRequest("Impresión", 12m, PaymentMethod.Cash),
            luis);
        Assert.True(sale.Success, sale.Message);

        var closed = await fixture.Service.CloseShiftAsync(new CloseShiftRequest(shiftId, 62m), luis);
        Assert.True(closed.Success, closed.Message);

        var detail = await fixture.Service.GetShiftDetailAsync(shiftId);
        Assert.NotNull(detail);
        Assert.Contains(detail.Activities, a =>
            a.Title == "Impresión" && a.Detail.Contains("efectivo"));
        Assert.Null(await fixture.Service.GetShiftDetailAsync(99999));
    }

    private static readonly byte[] OnePixelPng = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAusB9Wl2nWQAAAAASUVORK5CYII=");

    private static byte[] MinimalWav()
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);

        var sample = new byte[2];
        writer.Write("RIFF"u8.ToArray());
        writer.Write(36 + sample.Length);
        writer.Write("WAVE"u8.ToArray());
        writer.Write("fmt "u8.ToArray());
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(22050);
        writer.Write(22050 * sizeof(short));
        writer.Write((short)sizeof(short));
        writer.Write((short)16);
        writer.Write("data"u8.ToArray());
        writer.Write(sample.Length);
        writer.Write(sample);

        return stream.ToArray();
    }

    [Fact]
    public async Task Mover_sesion_de_billar_conserva_el_tiempo_y_no_hace_un_cobro_nuevo()
    {
        var fixture = await CreateFixtureAsync();
        await using var _ = fixture;

        var luis = await GetEmployeeIdAsync(fixture.Factory, "Luis");
        await fixture.Service.OpenShiftAsync(new OpenShiftRequest(luis, 0m));

        var origin = await GetResourceIdByCodeAsync(fixture.Factory, "BILLAR-1");
        var target = await GetResourceIdByCodeAsync(fixture.Factory, "BILLAR-2");
        var started = await fixture.Service.StartSessionAsync(
            new StartSessionRequest(origin, SessionMode.Prepaid, 60, PaymentMethod.Cash),
            luis);
        Assert.True(started.Success, started.Message);

        decimal amountBefore;
        await using (var db = fixture.Factory.CreateDbContext())
        {
            var before = await db.Sessions.SingleAsync(x => x.Id == started.Id!.Value);
            Assert.Equal(origin, before.ResourceId);
            amountBefore = before.PrepaidAmount;
        }

        var moved = await fixture.Service.MoveSessionAsync(
            new MoveSessionRequest(started.Id!.Value, target, luis));
        Assert.True(moved.Success, moved.Message);

        await using (var db = fixture.Factory.CreateDbContext())
        {
            var after = await db.Sessions.SingleAsync(x => x.Id == started.Id!.Value);
            Assert.Equal(target, after.ResourceId);
            Assert.Equal(60, after.PlannedMinutes);
            Assert.Equal(amountBefore, after.PrepaidAmount);
            Assert.Single(db.Sales.Where(x => x.SessionId == started.Id!.Value));
            Assert.Contains(
                db.AuditEntries,
                x => x.Action == "sesion-movida" && x.SessionId == started.Id!.Value);
        }

        Assert.Empty(fixture.Hub.Proxy.Messages);
    }

    [Fact]
    public async Task Mover_sesion_de_pc_bloquea_el_origen_y_entrega_el_tiempo_al_destino()
    {
        var fixture = await CreateFixtureAsync();
        await using var _ = fixture;

        var luis = await GetEmployeeIdAsync(fixture.Factory, "Luis");
        await fixture.Service.OpenShiftAsync(new OpenShiftRequest(luis, 0m));

        var agentKey = await GetAgentKeyAsync(fixture.Factory);
        var origin = await GetResourceIdByCodeAsync(fixture.Factory, "PC-01");
        var target = await GetResourceIdByCodeAsync(fixture.Factory, "PC-02");

        Assert.True((await fixture.Service.RegisterAgentAsync(
            new AgentRegistration("PC-01", agentKey, "ORIGEN", "192.168.1.101", "1.0.0", "Windows"),
            "conn-origen",
            "192.168.1.101")).Success);
        Assert.True((await fixture.Service.RegisterAgentAsync(
            new AgentRegistration("PC-02", agentKey, "DESTINO", "192.168.1.102", "1.0.0", "Windows"),
            "conn-destino",
            "192.168.1.102")).Success);

        var started = await fixture.Service.StartSessionAsync(
            new StartSessionRequest(origin, SessionMode.Prepaid, 60, PaymentMethod.Cash),
            luis);
        Assert.True(started.Success, started.Message);

        var moved = await fixture.Service.MoveSessionAsync(
            new MoveSessionRequest(started.Id!.Value, target, luis));
        Assert.True(moved.Success, moved.Message);

        Assert.Contains(
            fixture.Hub.Proxy.Messages,
            message => message.Args.Length > 0 &&
                       message.Args[0] is AgentCommand
                       {
                           Type: AgentCommandType.Lock,
                           Message: var text,
                       } &&
                       text.Contains("otra máquina", StringComparison.OrdinalIgnoreCase));

        Assert.Contains(
            fixture.Hub.Proxy.Messages,
            message => message.Args.Length > 0 &&
                       message.Args[0] is AgentCommand
                       {
                           Type: AgentCommandType.StartSession,
                           SessionId: var id,
                           StartedAtUtc: not null,
                           PricePerHour: > 0m,
                       } &&
                       id == started.Id!.Value);

        await using var db = fixture.Factory.CreateDbContext();
        Assert.Equal(target, (await db.Sessions.SingleAsync(x => x.Id == started.Id!.Value)).ResourceId);
    }

    [Fact]
    public async Task Mover_sesion_no_permite_cambiar_a_otro_modulo()
    {
        var fixture = await CreateFixtureAsync();
        await using var _ = fixture;

        var luis = await GetEmployeeIdAsync(fixture.Factory, "Luis");
        await fixture.Service.OpenShiftAsync(new OpenShiftRequest(luis, 0m));

        var billar = await GetResourceIdByCodeAsync(fixture.Factory, "BILLAR-1");
        var consola = await GetResourceIdByCodeAsync(fixture.Factory, "PS5-1");
        var started = await fixture.Service.StartSessionAsync(
            new StartSessionRequest(billar, SessionMode.Open, null, PaymentMethod.Cash),
            luis);
        Assert.True(started.Success, started.Message);

        var moved = await fixture.Service.MoveSessionAsync(
            new MoveSessionRequest(started.Id!.Value, consola, luis));
        Assert.False(moved.Success);
        Assert.Contains("mismo módulo", moved.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Monitoreo_de_pantalla_envia_ordenes_y_registra_actividad_a_revisar()
    {
        var fixture = await CreateFixtureAsync();
        await using var _ = fixture;

        var luis = await GetEmployeeIdAsync(fixture.Factory, "Luis");
        var agentKey = await GetAgentKeyAsync(fixture.Factory);
        var pc = await GetResourceIdByCodeAsync(fixture.Factory, "PC-01");

        Assert.True(await fixture.Service.VerifyAgentKeyAsync(agentKey));
        Assert.False(await fixture.Service.VerifyAgentKeyAsync("clave-mala"));

        Assert.True((await fixture.Service.RegisterAgentAsync(
            new AgentRegistration("PC-01", agentKey, "TEST-PC", "192.168.1.101", "1.0.0", "Windows"),
            "conn-monitor",
            "192.168.1.101")).Success);

        var start = await fixture.Service.SetScreenMonitoringAsync(pc, true, luis);
        Assert.True(start.Success, start.Message);
        Assert.Contains(
            fixture.Hub.Proxy.Messages,
            message => message.Args.Length > 0 &&
                       message.Args[0] is AgentCommand { Type: AgentCommandType.StartMonitoring });

        await fixture.Service.RecordScreenFrameAsync(
            new AgentScreenFrameUpload(
                "PC-01",
                agentKey,
                [1, 2, 3],
                fixture.Time.GetUtcNow(),
                "cmd",
                "C:\\Windows\\System32\\cmd.exe"),
            pc);

        var frame = fixture.Screens.Get(pc);
        Assert.NotNull(frame);
        Assert.True(frame.Suspicious);
        Assert.Equal("cmd", frame.ForegroundProcess);

        await using (var db = fixture.Factory.CreateDbContext())
        {
            Assert.Contains(db.AuditEntries, x => x.Action == "actividad-a-revisar");
        }

        var stop = await fixture.Service.SetScreenMonitoringAsync(pc, false, luis);
        Assert.True(stop.Success, stop.Message);
        Assert.Null(fixture.Screens.Get(pc));
        Assert.Contains(
            fixture.Hub.Proxy.Messages,
            message => message.Args.Length > 0 &&
                       message.Args[0] is AgentCommand { Type: AgentCommandType.StopMonitoring });
    }

    [Fact]
    public async Task Cerrar_turno_con_base_solo_lectura_devuelve_mensaje_claro_y_no_cierra_el_turno()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            $"cybercafe-readonly-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "cybercafe.db");

        var writable = await TestDbFactory.CreateFileAsync(path);
        int ownerId;
        int shiftId;
        try
        {
            ownerId = await GetEmployeeIdAsync(writable, "Dueño");
            var writableService = new CentralService(
                writable,
                new AgentRegistry(),
                new CapturingHubContext(),
                new TestTimeProvider(Start),
                NullLogger<CentralService>.Instance,
                new ProductImageStore(),
                new ScreenMonitorService());

            var opened = await writableService.OpenShiftAsync(new OpenShiftRequest(ownerId, 100m));
            Assert.True(opened.Success, opened.Message);
            shiftId = (await writableService.GetSnapshotAsync(ownerId)).CurrentShift!.ShiftId;
        }
        finally
        {
            await writable.DisposeAsync();
        }

        var readOnly = TestDbFactory.CreateReadOnly(path);
        try
        {
            var service = new CentralService(
                readOnly,
                new AgentRegistry(),
                new CapturingHubContext(),
                new TestTimeProvider(Start),
                NullLogger<CentralService>.Instance,
                new ProductImageStore(),
                new ScreenMonitorService());

            var result = await service.CloseShiftAsync(new CloseShiftRequest(shiftId, 100m), ownerId);

            Assert.False(result.Success);
            Assert.Contains("solo lectura", result.Message, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("turno sigue abierto", result.Message, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("SQLite Error 8", result.Message, StringComparison.Ordinal);
        }
        finally
        {
            await readOnly.DisposeAsync();
            Directory.Delete(directory, recursive: true);
        }
    }

    private static async Task<Fixture> CreateFixtureAsync(
        ProductImageStore? images = null,
        SoundFileStore? sounds = null)
    {
        var factory = await TestDbFactory.CreateAsync();
        var registry = new AgentRegistry();
        var screens = new ScreenMonitorService();
        var hub = new CapturingHubContext();
        var time = new TestTimeProvider(Start);
        var service = new CentralService(
            factory,
            registry,
            hub,
            time,
            NullLogger<CentralService>.Instance,
            images ?? new ProductImageStore(),
            screens,
            sounds);

        return new Fixture(factory, registry, time, service, hub, screens);
    }

    private static async Task<int> GetEmployeeIdAsync(TestDbFactory factory, string name)
    {
        await using var db = factory.CreateDbContext();
        return await db.Employees
            .Where(x => x.DisplayName == name)
            .Select(x => x.Id)
            .SingleAsync();
    }

    private static async Task<int> GetResourceAsync(TestDbFactory factory, ResourceType type)
    {
        await using var db = factory.CreateDbContext();
        return await db.Resources
            .Where(x => x.Type == type)
            .OrderBy(x => x.SortOrder)
            .Select(x => x.Id)
            .FirstAsync();
    }

    private static async Task<int> GetResourceIdByCodeAsync(TestDbFactory factory, string code)
    {
        await using var db = factory.CreateDbContext();
        return await db.Resources
            .Where(x => x.Code == code)
            .Select(x => x.Id)
            .SingleAsync();
    }

    private static async Task<string> GetAgentKeyAsync(TestDbFactory factory)
    {
        await using var db = factory.CreateDbContext();
        return await db.Settings
            .Where(x => x.Key == SettingKeys.AgentKey)
            .Select(x => x.Value)
            .SingleAsync();
    }

    private sealed class Fixture : IAsyncDisposable
    {
        public Fixture(
            TestDbFactory factory,
            AgentRegistry registry,
            TestTimeProvider time,
            CentralService service,
            CapturingHubContext hub,
            ScreenMonitorService screens)
        {
            Factory = factory;
            Registry = registry;
            Time = time;
            Service = service;
            Hub = hub;
            Screens = screens;
        }

        public TestDbFactory Factory { get; }
        public AgentRegistry Registry { get; }
        public TestTimeProvider Time { get; }
        public CentralService Service { get; }
        public CapturingHubContext Hub { get; }
        public ScreenMonitorService Screens { get; }

        public async ValueTask DisposeAsync() => await Factory.DisposeAsync();
    }
}

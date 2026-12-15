using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CyberCafe.Contracts;
using CyberCafe.Data;
using CyberCafe.Domain;
using CyberCafe.Domain.Billing;
using CyberCafe.Domain.Security;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace CyberCafe.Server;

public sealed class CentralService
{
    private static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("es-BO");

    private readonly IDbContextFactory<CafeDbContext> _dbFactory;
    private readonly AgentRegistry _agents;
    private readonly IHubContext<AgentHub> _hub;
    private readonly TimeProvider _time;
    private readonly ILogger<CentralService> _logger;
    private readonly ProductImageStore _images;
    private readonly SoundFileStore _sounds;
    private readonly ScreenMonitorService _screens;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly ConcurrentDictionary<int, DateTimeOffset> _maintenance = new();

    public CentralService(
        IDbContextFactory<CafeDbContext> dbFactory,
        AgentRegistry agents,
        IHubContext<AgentHub> hub,
        TimeProvider time,
        ILogger<CentralService> logger,
        ProductImageStore images,
        ScreenMonitorService screens,
        SoundFileStore? sounds = null)
    {
        _dbFactory = dbFactory;
        _agents = agents;
        _hub = hub;
        _time = time;
        _logger = logger;
        _images = images;
        _screens = screens;
        _sounds = sounds ?? new SoundFileStore();
    }

    /// <summary>Se dispara después de cualquier cambio importante (sesión, venta, turno).</summary>
    public event Action? Changed;

    /// <summary>
    /// Se dispara por cada prepago que se quedó sin tiempo. La central escucha este aviso
    /// para sonar la alarma de los billares y consolas, que no tienen agente propio.
    /// </summary>
    public event Action<SessionExpiredNotice>? SessionTimeExpired;

    private DateTimeOffset Now => _time.GetUtcNow();

    // ---------------------------------------------------------------------
    // Login y turnos
    // ---------------------------------------------------------------------

    public async Task<LoginResult> LoginAsync(
        int employeeId,
        string password,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);

        var employee = await db.Employees.FirstOrDefaultAsync(x => x.Id == employeeId, cancellationToken);
        if (employee is null || !employee.IsActive)
        {
            return new LoginResult(false, "Ese perfil no está disponible.");
        }

        var hashKey = employee.Role == EmployeeRole.Owner
            ? SettingKeys.OwnerPasswordHash
            : SettingKeys.StaffPasswordHash;

        var hash = await db.Settings
            .Where(x => x.Key == hashKey)
            .Select(x => x.Value)
            .FirstOrDefaultAsync(cancellationToken);

        if (!PasswordHasher.Verify(password, hash))
        {
            return new LoginResult(false, "Contraseña incorrecta.");
        }

        var shift = await db.Shifts
            .AsNoTracking()
            .Include(x => x.Employee)
            .Include(x => x.Sales)
            .Include(x => x.Movements)
            .FirstOrDefaultAsync(
                x => x.EmployeeId == employee.Id && x.Status == ShiftStatus.Open,
                cancellationToken);

        return new LoginResult(
            true,
            $"Bienvenido, {employee.DisplayName}.",
            ToEmployeeView(employee),
            shift is null,
            shift is null ? null : ToView(BuildSummary(shift)));
    }

    public async Task<OperationResult> OpenShiftAsync(
        OpenShiftRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request.OpeningCash < 0)
        {
            return OperationResult.Fail("La Caja Inicial no puede ser negativa.");
        }

        await _gate.WaitAsync(cancellationToken);
        var changed = false;
        try
        {
            await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);

            var employee = await db.Employees
                .FirstOrDefaultAsync(x => x.Id == request.EmployeeId && x.IsActive, cancellationToken);
            if (employee is null)
            {
                return OperationResult.Fail("Perfil no válido.");
            }

            var alreadyOpen = await db.Shifts.AnyAsync(
                x => x.EmployeeId == employee.Id && x.Status == ShiftStatus.Open,
                cancellationToken);
            if (alreadyOpen)
            {
                return OperationResult.Fail($"{employee.DisplayName} ya tiene un turno abierto.");
            }

            // Solo el personal anota con cuántos productos se le entrega el turno.
            // El dueño abre directamente y no registra este conteo.
            // El conteo del personal también actualiza la Cantidad (stock) real de
            // cada producto, porque hay días con más o menos unidades.
            List<ProductCountLine>? counts = null;
            var productNames = new Dictionary<int, string>();
            if (employee.Role != EmployeeRole.Owner && request.InitialProductCounts is { Count: > 0 })
            {
                if (request.InitialProductCounts.Any(x => x.Quantity < 0))
                {
                    return OperationResult.Fail("Las cantidades de productos no pueden ser negativas.");
                }

                var products = await db.Products
                    .Where(x => x.IsActive)
                    .ToDictionaryAsync(x => x.Id, cancellationToken);
                productNames = products.ToDictionary(x => x.Key, x => x.Value.Name);

                if (request.InitialProductCounts.Any(x => !products.ContainsKey(x.ProductId)))
                {
                    return OperationResult.Fail("Uno de los productos contados ya no está disponible.");
                }

                var counted = request.InitialProductCounts
                    .GroupBy(x => x.ProductId)
                    .ToDictionary(x => x.Key, x => x.Sum(y => y.Quantity));

                // La cantidad que anotó el empleado pasa a ser la cantidad real del
                // producto. Se aplica también el 0 para poder marcar un producto agotado.
                foreach (var (productId, quantity) in counted)
                {
                    products[productId].Stock = quantity;
                }

                counts = counted
                    .Where(x => x.Value > 0)
                    .OrderBy(x => x.Key)
                    .Select(x => new ProductCountLine(x.Key, x.Value))
                    .ToList();
            }

            var shift = new Shift
            {
                EmployeeId = employee.Id,
                OpenedAt = Now,
                OpeningCash = request.OpeningCash,
                Status = ShiftStatus.Open,
                InitialProductCounts = counts is { Count: > 0 }
                    ? JsonSerializer.Serialize(counts)
                    : null,
            };

            db.Shifts.Add(shift);
            var audit = $"Caja Inicial: {Money(request.OpeningCash)} Bs.";
            if (counts is { Count: > 0 })
            {
                var detalle = counts.Select(x =>
                    $"{productNames.GetValueOrDefault(x.ProductId, $"Producto {x.ProductId}")} ×{x.Quantity}");
                audit += $" Productos dejados: {string.Join(", ", detalle)}.";
            }

            AddAudit(db, employee.Id, "turno-abierto", audit);
            await db.SaveChangesAsync(cancellationToken);

            // Relevo de turno: las sesiones que quedaron activas en turnos cerrados
            // pasan al turno nuevo y a la persona que lo abre, para que pueda cobrarlas.
            var carriedOver = await db.Sessions
                .Include(x => x.Employee)
                .Include(x => x.Shift)
                .Where(x => x.Status == SessionStatus.Active
                            && x.ShiftId != shift.Id
                            && x.Shift != null
                            && x.Shift.Status == ShiftStatus.Closed)
                .ToListAsync(cancellationToken);

            foreach (var carried in carriedOver)
            {
                var previousOwner = carried.Employee?.DisplayName ?? "otro empleado";
                var transferNote = $"Iniciada por {previousOwner}; traspasada a {employee.DisplayName} el {Now.ToLocalTime():dd/MM HH:mm}.";
                carried.Notes = string.IsNullOrWhiteSpace(carried.Notes)
                    ? transferNote
                    : $"{carried.Notes} {transferNote}";
                carried.EmployeeId = employee.Id;
                carried.ShiftId = shift.Id;

                AddAudit(
                    db,
                    employee.Id,
                    "sesion-traspasada",
                    transferNote,
                    carried.ResourceId,
                    carried.Id);
            }

            if (carriedOver.Count > 0)
            {
                await db.SaveChangesAsync(cancellationToken);
            }

            changed = true;

            var carriedText = carriedOver.Count switch
            {
                0 => string.Empty,
                1 => " Se traspasó 1 sesión activa del turno anterior.",
                _ => $" Se traspasaron {carriedOver.Count} sesiones activas del turno anterior.",
            };

            return OperationResult.Ok($"Turno abierto para {employee.DisplayName}.{carriedText}", shift.Id);
        }
        finally
        {
            _gate.Release();
            if (changed)
            {
                NotifyChanged();
            }
        }
    }

    public async Task<OperationResult> CloseShiftAsync(
        CloseShiftRequest request,
        int currentEmployeeId,
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        var changed = false;
        try
        {
            await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);

            var current = await db.Employees
                .FirstOrDefaultAsync(x => x.Id == currentEmployeeId && x.IsActive, cancellationToken);
            if (current is null)
            {
                return OperationResult.Fail("Perfil no válido.");
            }

            var shift = await db.Shifts
                .Include(x => x.Employee)
                .Include(x => x.Sales)
                .Include(x => x.Movements)
                .FirstOrDefaultAsync(x => x.Id == request.ShiftId, cancellationToken);

            if (shift is null || shift.Status == ShiftStatus.Closed)
            {
                return OperationResult.Fail("El turno no existe o ya está cerrado.");
            }

            if (shift.EmployeeId != current.Id && current.Role != EmployeeRole.Owner)
            {
                return OperationResult.Fail("Solo puedes cerrar tu propio turno.");
            }

            // Las sesiones activas no se cortan al cerrar caja: se dejan vivas y se
            // traspasan al siguiente turno que se abra (ver OpenShiftAsync).
            var activeSessions = await db.Sessions.CountAsync(
                x => x.ShiftId == shift.Id && x.Status == SessionStatus.Active,
                cancellationToken);

            var summary = BuildSummary(shift);
            shift.CountedCash = request.CountedCash;
            shift.ExpectedCash = summary.ExpectedCash;
            shift.Difference = Math.Round(
                request.CountedCash - summary.ExpectedCash,
                2,
                MidpointRounding.AwayFromZero);
            shift.ClosedAt = Now;
            shift.Status = ShiftStatus.Closed;
            shift.Notes = request.Notes;

            AddAudit(db, current.Id, "turno-cerrado",
                $"Total vendido: {Money(summary.TotalSales)} Bs; esperado: {Money(summary.ExpectedCash)} Bs; contado: {Money(request.CountedCash)} Bs; diferencia: {Money(shift.Difference.Value)} Bs.");
            if (activeSessions > 0)
            {
                AddAudit(
                    db,
                    current.Id,
                    "turno-cerrado-con-sesiones",
                    $"Quedan {activeSessions} sesión(es) activas. Se traspasarán al siguiente turno que se abra.");
            }

            // Al terminar el turno, los productos vuelven a la cantidad predeterminada
            // del dueño para que el siguiente empleado empiece con el número correcto.
            var productsToReset = await db.Products
                .Where(x => x.BaseStock != null && x.Stock != x.BaseStock)
                .ToListAsync(cancellationToken);
            foreach (var product in productsToReset)
            {
                product.Stock = product.BaseStock;
            }

            await db.SaveChangesAsync(cancellationToken);
            changed = true;

            var differenceText = shift.Difference == 0
                ? "cuadra perfecto"
                : $"diferencia {Money(shift.Difference.Value)} Bs";
            var handoffText = activeSessions switch
            {
                0 => string.Empty,
                1 => " · 1 sesión sigue activa y pasará al siguiente turno",
                _ => $" · {activeSessions} sesiones siguen activas y pasarán al siguiente turno",
            };

            return OperationResult.Ok(
                $"Turno cerrado. Total vendido {Money(summary.TotalSales)} Bs · Esperado en caja {Money(summary.ExpectedCash)} Bs · {differenceText}{handoffText}.",
                shift.Id);
        }
        catch (Exception ex) when (DatabaseDiagnostics.IsReadOnlyError(ex))
        {
            var path = AppPaths.DatabasePath;
            _logger.LogError(
                ex,
                "No se pudo cerrar el turno {ShiftId}: SQLite readonly. {Diagnostics}",
                request.ShiftId,
                DatabaseDiagnostics.Inspect(path));

            return OperationResult.Fail(
                DatabaseDiagnostics.FriendlyWriteError(ex, path, "el cierre del turno"));
        }
        finally
        {
            _gate.Release();
            if (changed)
            {
                NotifyChanged();
            }
        }
    }

    public async Task<OperationResult> AddCashMovementAsync(
        int employeeId,
        CashMovementType type,
        decimal amount,
        string description,
        CancellationToken cancellationToken = default)
    {
        if (amount <= 0)
        {
            return OperationResult.Fail("El monto debe ser mayor a cero.");
        }

        await _gate.WaitAsync(cancellationToken);
        var changed = false;
        try
        {
            await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);

            var shift = await db.Shifts.FirstOrDefaultAsync(
                x => x.EmployeeId == employeeId && x.Status == ShiftStatus.Open,
                cancellationToken);
            if (shift is null)
            {
                return OperationResult.Fail("No tienes un turno abierto.");
            }

            db.CashMovements.Add(new CashMovement
            {
                ShiftId = shift.Id,
                EmployeeId = employeeId,
                Type = type,
                Amount = amount,
                Description = description,
                CreatedAt = Now,
            });

            AddAudit(db, employeeId, "movimiento-caja",
                $"{type}: {Money(amount)} Bs. {description}");
            await db.SaveChangesAsync(cancellationToken);
            changed = true;

            return OperationResult.Ok("Movimiento de caja registrado.");
        }
        finally
        {
            _gate.Release();
            if (changed)
            {
                NotifyChanged();
            }
        }
    }

    // ---------------------------------------------------------------------
    // Sesiones
    // ---------------------------------------------------------------------

    public async Task<OperationResult> StartSessionAsync(
        StartSessionRequest request,
        int employeeId,
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        var changed = false;
        try
        {
            await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);

            var employee = await db.Employees
                .FirstOrDefaultAsync(x => x.Id == employeeId && x.IsActive, cancellationToken);
            if (employee is null)
            {
                return OperationResult.Fail("Perfil no válido.");
            }

            var shift = await db.Shifts.FirstOrDefaultAsync(
                x => x.EmployeeId == employee.Id && x.Status == ShiftStatus.Open,
                cancellationToken);
            if (shift is null)
            {
                return OperationResult.Fail("Primero abre tu turno de caja.");
            }

            var resource = await db.Resources
                .Include(x => x.RatePlan)
                .FirstOrDefaultAsync(x => x.Id == request.ResourceId, cancellationToken);
            if (resource is null || !resource.IsActive)
            {
                return OperationResult.Fail("El recurso no existe o está desactivado.");
            }

            if (resource.RatePlan is null)
            {
                return OperationResult.Fail("El recurso no tiene una tarifa asignada.");
            }

            if (resource.HasAgent && !_agents.IsOnline(resource.Id))
            {
                return OperationResult.Fail(
                    $"El agente de {resource.Name} no está conectado. Revisa la red o el programa del cliente.");
            }

            var hasActive = await db.Sessions.AnyAsync(
                x => x.ResourceId == resource.Id && x.Status == SessionStatus.Active,
                cancellationToken);
            if (hasActive)
            {
                return OperationResult.Fail($"{resource.Name} ya tiene una sesión activa.");
            }

            var now = Now;
            var plan = resource.RatePlan;
            var controllerCount = request.ControllerCount < 1 ? 1 : request.ControllerCount;
            var supportsControllers = resource.Type == ResourceType.Ps5;
            if (controllerCount > 1 && !supportsControllers)
            {
                return OperationResult.Fail("Los mandos extra solo están disponibles para consolas PS5.");
            }

            if (controllerCount > 4)
            {
                return OperationResult.Fail("Solo se permiten hasta 4 mandos.");
            }

            var effectivePricePerHour = plan.PricePerHour * controllerCount;
            var snapshot = new BillingSnapshot(
                effectivePricePerHour,
                plan.MinimumMinutes,
                plan.BillingIncrementMinutes,
                plan.GraceMinutes);

            int? plannedMinutes = null;
            DateTimeOffset? plannedEnd = null;
            var prepaidAmount = 0m;

            if (request.Mode == SessionMode.Prepaid)
            {
                if (request.PlannedMinutes is null or <= 0)
                {
                    return OperationResult.Fail("Indica cuántos minutos va a usar el cliente.");
                }

                plannedMinutes = request.PlannedMinutes.Value;
                plannedEnd = now.AddMinutes(plannedMinutes.Value);
                prepaidAmount = BillingCalculator
                    .CalculateForMinutes(plannedMinutes.Value, snapshot)
                    .Amount;
            }

            var session = new CafeSession
            {
                ResourceId = resource.Id,
                EmployeeId = employee.Id,
                ShiftId = shift.Id,
                Mode = request.Mode,
                Status = SessionStatus.Active,
                StartedAt = now,
                PlannedMinutes = plannedMinutes,
                PlannedEndAt = plannedEnd,
                PrepaidAmount = prepaidAmount,
                ControllerCount = controllerCount,
                RatePlanId = plan.Id,
                RatePlanName = plan.Name,
                PricePerHour = effectivePricePerHour,
                MinimumMinutes = plan.MinimumMinutes,
                BillingIncrementMinutes = plan.BillingIncrementMinutes,
                GraceMinutes = plan.GraceMinutes,
                Notes = request.Notes,
                LastHeartbeatAt = now,
                CreatedAt = now,
            };

            var controllerText = controllerCount > 1 ? $" · {controllerCount} mandos" : string.Empty;

            if (prepaidAmount > 0)
            {
                session.Sales.Add(new Sale
                {
                    ShiftId = shift.Id,
                    EmployeeId = employee.Id,
                    Kind = SaleKind.Session,
                    Description = $"{resource.Name} · {plannedMinutes} min prepago{controllerText}",
                    Quantity = 1,
                    UnitPrice = prepaidAmount,
                    Total = prepaidAmount,
                    PaymentMethod = request.PaymentMethod,
                    CreatedAt = now,
                });
            }

            db.Sessions.Add(session);
            _maintenance.TryRemove(resource.Id, out _);
            await db.SaveChangesAsync(cancellationToken);

            var sent = true;
            if (resource.HasAgent)
            {
                sent = await SendToResourceAsync(
                    resource.Id,
                    new AgentCommand(
                        AgentCommandType.StartSession,
                        Message: "Sesión iniciada. ¡Disfruta!",
                        SessionId: session.Id,
                        EndsAtUtc: session.PlannedEndAt,
                        PlannedMinutes: session.PlannedMinutes,
                        PrepaidAmount: session.PrepaidAmount,
                        ResourceName: resource.Name,
                        StartedAtUtc: session.StartedAt,
                        PricePerHour: session.PricePerHour,
                        MinimumMinutes: session.MinimumMinutes,
                        BillingIncrementMinutes: session.BillingIncrementMinutes,
                        GraceMinutes: session.GraceMinutes),
                    cancellationToken);
            }

            if (resource.HasAgent && !sent)
            {
                session.Status = SessionStatus.Cancelled;
                session.EndedAt = now;
                session.EndReason = "El agente no respondió";
                foreach (var sale in session.Sales)
                {
                    sale.IsVoided = true;
                    sale.VoidReason = "Sesión cancelada: agente no respondió";
                    sale.VoidedAt = now;
                }

                AddAudit(db, employee.Id, "sesion-cancelada",
                    $"{resource.Name}: el agente no respondió.", resource.Id, session.Id);
                await db.SaveChangesAsync(cancellationToken);
                return OperationResult.Fail(
                    "El agente no respondió al desbloqueo. La sesión se canceló y el cobro quedó anulado.");
            }

            AddAudit(db, employee.Id, "sesion-iniciada",
                $"{resource.Name} · {(request.Mode == SessionMode.Prepaid ? $"{plannedMinutes} min prepago" : "tiempo libre")}{controllerText} · {Money(prepaidAmount)} Bs.",
                resource.Id, session.Id);

            await db.SaveChangesAsync(cancellationToken);
            changed = true;

            var description = request.Mode == SessionMode.Prepaid
                ? $"{resource.Name}: {plannedMinutes} min por {Money(prepaidAmount)} Bs."
                : $"{resource.Name}: tiempo libre iniciado.";

            return OperationResult.Ok(description, session.Id);
        }
        finally
        {
            _gate.Release();
            if (changed)
            {
                NotifyChanged();
            }
        }
    }

    public async Task<OperationResult> StopSessionAsync(
        StopSessionRequest request,
        int employeeId,
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        var changed = false;
        try
        {
            await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);

            var current = await db.Employees
                .FirstOrDefaultAsync(x => x.Id == employeeId && x.IsActive, cancellationToken);
            if (current is null)
            {
                return OperationResult.Fail("Perfil no válido.");
            }

            var session = await db.Sessions
                .Include(x => x.Resource)
                .Include(x => x.Employee)
                .Include(x => x.Shift)
                .Include(x => x.Sales)
                .FirstOrDefaultAsync(x => x.Id == request.SessionId, cancellationToken);

            if (session is null || session.Status != SessionStatus.Active)
            {
                return OperationResult.Fail("La sesión no existe o ya terminó.");
            }

            if (session.EmployeeId != current.Id && current.Role != EmployeeRole.Owner)
            {
                return OperationResult.Fail(
                    $"Esta sesión la inició {session.Employee?.DisplayName ?? "otro empleado"}. Solo esa persona o el dueño pueden cerrarla.");
            }

            var collector = await ResolveCollectorAsync(db, session, current, cancellationToken);
            if (collector is null)
            {
                return OperationResult.Fail(
                    current.Role == EmployeeRole.Owner && session.EmployeeId != current.Id
                        ? "Abre tu turno de caja para poder cobrar esta sesión."
                        : "No tienes un turno abierto.");
            }

            var (collectorEmployeeId, collectorShiftId) = collector.Value;
            var now = Now;
            var quote = SessionChargeCalculator.Calculate(session, now);

            var extra = quote.ExtraDue;
            var waived = false;
            if (request.WaiveExtra && extra > 0)
            {
                if (current.Role != EmployeeRole.Owner)
                {
                    return OperationResult.Fail("Solo el dueño puede condonar un cobro.");
                }

                waived = true;
                extra = 0;
            }

            var amountToCharge = session.Mode == SessionMode.Open ? quote.TotalCharge : extra;
            if (waived)
            {
                amountToCharge = 0;
            }

            if (amountToCharge > 0)
            {
                db.Sales.Add(new Sale
                {
                    ShiftId = collectorShiftId,
                    EmployeeId = collectorEmployeeId,
                    SessionId = session.Id,
                    Kind = SaleKind.Session,
                    Description = session.Mode == SessionMode.Prepaid
                        ? $"{session.Resource?.Name} · tiempo extra"
                        : $"{session.Resource?.Name} · {quote.BillableMinutes} min",
                    Quantity = 1,
                    UnitPrice = amountToCharge,
                    Total = amountToCharge,
                    PaymentMethod = request.PaymentMethod,
                    CreatedAt = now,
                });
            }

            session.Status = SessionStatus.Finished;
            session.EndedAt = now;
            session.EndReason = waived
                ? "Finalizada · cobro extra condonado por el dueño"
                : "Finalizada por empleado";

            AddAudit(db, current.Id, "sesion-finalizada",
                $"{session.Resource?.Name}: {quote.ElapsedMinutes} min reales, {quote.BillableMinutes} min cobrados, total {Money(quote.TotalCharge)} Bs, cobrado ahora {Money(amountToCharge)} Bs.",
                session.ResourceId, session.Id);

            await db.SaveChangesAsync(cancellationToken);

            if (session.Resource?.HasAgent == true)
            {
                await SendToResourceAsync(
                    session.ResourceId,
                    new AgentCommand(AgentCommandType.Lock, "Sesión finalizada. Gracias por tu visita."),
                    cancellationToken);
            }

            changed = true;

            var message = session.Mode == SessionMode.Prepaid
                ? $"Sesión finalizada. Total {Money(quote.TotalCharge)} Bs · Prepago {Money(session.PrepaidAmount)} Bs · Cobrar ahora {Money(amountToCharge)} Bs."
                : $"Sesión finalizada. Tiempo {quote.BillableMinutes} min · Total a cobrar {Money(amountToCharge)} Bs.";

            if (quote.UnusedPrepaid > 0)
            {
                message += $" Tiempo no usado: {Money(quote.UnusedPrepaid)} Bs (no se devuelve automáticamente).";
            }

            return OperationResult.Ok(message, session.Id);
        }
        finally
        {
            _gate.Release();
            if (changed)
            {
                NotifyChanged();
            }
        }
    }

    public async Task<OperationResult> ExtendSessionAsync(
        ExtendSessionRequest request,
        int employeeId,
        CancellationToken cancellationToken = default)
    {
        if (request.AdditionalMinutes <= 0)
        {
            return OperationResult.Fail("Los minutos adicionales deben ser mayores a cero.");
        }

        await _gate.WaitAsync(cancellationToken);
        var changed = false;
        try
        {
            await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);

            var current = await db.Employees
                .FirstOrDefaultAsync(x => x.Id == employeeId && x.IsActive, cancellationToken);
            if (current is null)
            {
                return OperationResult.Fail("Perfil no válido.");
            }

            var session = await db.Sessions
                .Include(x => x.Resource)
                .Include(x => x.Employee)
                .FirstOrDefaultAsync(x => x.Id == request.SessionId, cancellationToken);

            if (session is null || session.Status != SessionStatus.Active)
            {
                return OperationResult.Fail("La sesión no existe o ya terminó.");
            }

            if (session.Mode != SessionMode.Prepaid)
            {
                return OperationResult.Fail("Solo se puede extender una sesión prepago.");
            }

            if (session.EmployeeId != current.Id && current.Role != EmployeeRole.Owner)
            {
                return OperationResult.Fail("Solo quien inició la sesión o el dueño pueden extenderla.");
            }

            var now = Now;
            if (session.PlannedEndAt is null || session.PlannedEndAt <= now)
            {
                return OperationResult.Fail("El tiempo prepago ya terminó. Inicia una sesión nueva.");
            }

            var collector = await ResolveCollectorAsync(db, session, current, cancellationToken);
            if (collector is null)
            {
                return OperationResult.Fail("No tienes un turno abierto para cobrar la extensión.");
            }

            var (collectorEmployeeId, collectorShiftId) = collector.Value;
            var oldPlanned = session.PlannedMinutes ?? 0;
            var newPlanned = oldPlanned + request.AdditionalMinutes;
            var oldCharge = session.PrepaidAmount;
            var newCharge = BillingCalculator
                .CalculateForMinutes(newPlanned, session.Billing)
                .Amount;
            var delta = Math.Max(0m, newCharge - oldCharge);

            session.PlannedMinutes = newPlanned;
            session.PlannedEndAt = session.PlannedEndAt.Value.AddMinutes(request.AdditionalMinutes);
            session.PrepaidAmount = newCharge;

            if (delta > 0)
            {
                db.Sales.Add(new Sale
                {
                    ShiftId = collectorShiftId,
                    EmployeeId = collectorEmployeeId,
                    SessionId = session.Id,
                    Kind = SaleKind.Session,
                    Description = $"{session.Resource?.Name} · +{request.AdditionalMinutes} min",
                    Quantity = 1,
                    UnitPrice = delta,
                    Total = delta,
                    PaymentMethod = request.PaymentMethod,
                    CreatedAt = now,
                });
            }

            AddAudit(db, current.Id, "sesion-extendida",
                $"{session.Resource?.Name}: +{request.AdditionalMinutes} min por {Money(delta)} Bs. Nuevo total prepago {Money(newCharge)} Bs.",
                session.ResourceId, session.Id);

            await db.SaveChangesAsync(cancellationToken);

            if (session.Resource?.HasAgent == true)
            {
                await SendToResourceAsync(
                    session.ResourceId,
                    new AgentCommand(
                        AgentCommandType.ExtendSession,
                        Message: "Tiempo extendido.",
                        SessionId: session.Id,
                        EndsAtUtc: session.PlannedEndAt,
                        PlannedMinutes: session.PlannedMinutes,
                        PrepaidAmount: session.PrepaidAmount,
                        ResourceName: session.Resource.Name,
                        StartedAtUtc: session.StartedAt,
                        PricePerHour: session.PricePerHour,
                        MinimumMinutes: session.MinimumMinutes,
                        BillingIncrementMinutes: session.BillingIncrementMinutes,
                        GraceMinutes: session.GraceMinutes),
                    cancellationToken);
            }

            changed = true;

            return OperationResult.Ok(
                $"Se agregaron {request.AdditionalMinutes} min por {Money(delta)} Bs. Nuevo tiempo: {newPlanned} min.",
                session.Id);
        }
        finally
        {
            _gate.Release();
            if (changed)
            {
                NotifyChanged();
            }
        }
    }

    /// <summary>
    /// Mueve una sesión activa a otra máquina del mismo tipo. El tiempo, el cobro
    /// y la tarifa congelada viajan con la sesión: no se genera una venta nueva.
    /// </summary>
    public async Task<OperationResult> MoveSessionAsync(
        MoveSessionRequest request,
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        var changed = false;
        try
        {
            await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);

            var employee = await db.Employees
                .FirstOrDefaultAsync(x => x.Id == request.EmployeeId && x.IsActive, cancellationToken);
            if (employee is null)
            {
                return OperationResult.Fail("No hay una persona de turno válida.");
            }

            var session = await db.Sessions
                .Include(x => x.Resource)
                .FirstOrDefaultAsync(
                    x => x.Id == request.SessionId && x.Status == SessionStatus.Active,
                    cancellationToken);
            if (session is null || session.Resource is null)
            {
                return OperationResult.Fail("La sesión ya no está activa.");
            }

            var source = session.Resource;
            var target = await db.Resources
                .FirstOrDefaultAsync(x => x.Id == request.TargetResourceId && x.IsActive, cancellationToken);
            if (target is null)
            {
                return OperationResult.Fail("La máquina de destino no existe o está desactivada.");
            }

            if (target.Id == source.Id)
            {
                return OperationResult.Fail("La sesión ya está en esa máquina.");
            }

            if (target.Type != source.Type)
            {
                return OperationResult.Fail(
                    "Solo puedes mover la sesión a otra máquina del mismo módulo. Usa el botón del módulo correspondiente.");
            }

            var targetBusy = await db.Sessions.AnyAsync(
                x => x.ResourceId == target.Id && x.Status == SessionStatus.Active,
                cancellationToken);
            if (targetBusy)
            {
                return OperationResult.Fail($"{target.Name} ya tiene una sesión activa.");
            }

            if (target.HasAgent && !_agents.IsOnline(target.Id))
            {
                return OperationResult.Fail(
                    $"El agente de {target.Name} no está conectado. Enciende esa PC y vuelve a intentarlo.");
            }

            var sourceOnline = source.HasAgent && _agents.IsOnline(source.Id);
            var note = $"Trasladada de {source.Name} a {target.Name} por {employee.DisplayName} el {Now.ToLocalTime():dd/MM HH:mm}.";
            session.Notes = string.IsNullOrWhiteSpace(session.Notes)
                ? note
                : $"{session.Notes} {note}";
            session.ResourceId = target.Id;
            session.LastHeartbeatAt = Now;

            _screens.Clear(source.Id);
            AddAudit(db, employee.Id, "sesion-movida", note, target.Id, session.Id);
            await db.SaveChangesAsync(cancellationToken);

            if (sourceOnline)
            {
                await SendToResourceAsync(
                    source.Id,
                    new AgentCommand(
                        AgentCommandType.Lock,
                        "Tu tiempo continúa en otra máquina. Pide al encargado que te indique cuál."),
                    cancellationToken);
            }

            var targetWarning = string.Empty;
            if (target.HasAgent)
            {
                var sent = await SendToResourceAsync(
                    target.Id,
                    new AgentCommand(
                        AgentCommandType.StartSession,
                        Message: "Tu tiempo continúa en esta máquina. ¡Disfruta!",
                        SessionId: session.Id,
                        EndsAtUtc: session.PlannedEndAt,
                        PlannedMinutes: session.PlannedMinutes,
                        PrepaidAmount: session.PrepaidAmount,
                        ResourceName: target.Name,
                        StartedAtUtc: session.StartedAt,
                        PricePerHour: session.PricePerHour,
                        MinimumMinutes: session.MinimumMinutes,
                        BillingIncrementMinutes: session.BillingIncrementMinutes,
                        GraceMinutes: session.GraceMinutes),
                    cancellationToken);

                if (!sent)
                {
                    targetWarning = " La sesión se movió, pero el agente destino no confirmó; revisa esa PC.";
                }
            }

            changed = true;
            return OperationResult.Ok($"{note}{targetWarning}", session.Id);
        }
        finally
        {
            _gate.Release();
            if (changed)
            {
                NotifyChanged();
            }
        }
    }

    public async Task<OperationResult> CancelSessionAsync(
        int sessionId,
        int employeeId,
        string reason,
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        var changed = false;
        try
        {
            await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);

            var current = await db.Employees
                .FirstOrDefaultAsync(x => x.Id == employeeId && x.IsActive, cancellationToken);
            if (current is null)
            {
                return OperationResult.Fail("No hay una persona de turno válida.");
            }

            var session = await db.Sessions
                .Include(x => x.Resource)
                .Include(x => x.Sales)
                .FirstOrDefaultAsync(x => x.Id == sessionId, cancellationToken);

            if (session is null || session.Status != SessionStatus.Active)
            {
                return OperationResult.Fail("La sesión no existe o ya terminó.");
            }

            var now = Now;
            if (now - session.StartedAt >= TimeSpan.FromMinutes(5))
            {
                return OperationResult.Fail("La sesión ya pasó de 5 minutos y no se puede cancelar.");
            }

            session.Status = SessionStatus.Cancelled;
            session.EndedAt = now;
            session.EndReason = string.IsNullOrWhiteSpace(reason)
                ? "Cancelada antes de los 5 minutos"
                : reason;

            foreach (var sale in session.Sales.Where(x => !x.IsVoided))
            {
                sale.IsVoided = true;
                sale.VoidReason = session.EndReason;
                sale.VoidedAt = now;
            }

            AddAudit(db, current.Id, "sesion-cancelada",
                $"{session.Resource?.Name}: {session.EndReason}", session.ResourceId, session.Id);
            await db.SaveChangesAsync(cancellationToken);

            if (session.Resource?.HasAgent == true)
            {
                await SendToResourceAsync(
                    session.ResourceId,
                    new AgentCommand(AgentCommandType.Lock, "Sesión cancelada."),
                    cancellationToken);
            }

            changed = true;
            return OperationResult.Ok("Sesión cancelada y cobros anulados.", session.Id);
        }
        finally
        {
            _gate.Release();
            if (changed)
            {
                NotifyChanged();
            }
        }
    }

    // ---------------------------------------------------------------------
    // Productos
    // ---------------------------------------------------------------------

    public async Task<OperationResult> SellProductsAsync(
        ProductSaleRequest request,
        int employeeId,
        CancellationToken cancellationToken = default)
    {
        if (request.Lines.Count == 0)
        {
            return OperationResult.Fail("Agrega al menos un producto.");
        }

        var grouped = request.Lines
            .Where(x => x.Quantity > 0)
            .GroupBy(x => x.ProductId)
            .Select(g => new { ProductId = g.Key, Quantity = g.Sum(x => x.Quantity) })
            .ToList();

        if (grouped.Count == 0)
        {
            return OperationResult.Fail("Las cantidades deben ser mayores a cero.");
        }

        await _gate.WaitAsync(cancellationToken);
        var changed = false;
        try
        {
            await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);

            var shift = await db.Shifts.FirstOrDefaultAsync(
                x => x.EmployeeId == employeeId && x.Status == ShiftStatus.Open,
                cancellationToken);
            if (shift is null)
            {
                return OperationResult.Fail("Primero abre tu turno de caja.");
            }

            var ids = grouped.Select(x => x.ProductId).ToList();
            var products = await db.Products
                .Where(x => ids.Contains(x.Id) && x.IsActive)
                .ToListAsync(cancellationToken);

            if (products.Count != ids.Count)
            {
                return OperationResult.Fail("Uno de los productos ya no está disponible.");
            }

            var now = Now;
            decimal total = 0;
            var createdSales = new List<Sale>();
            foreach (var line in grouped)
            {
                var product = products.First(x => x.Id == line.ProductId);
                if (product.Stock is not null && product.Stock < line.Quantity)
                {
                    return OperationResult.Fail(
                        $"Stock insuficiente de {product.Name}. Quedan {product.Stock}.");
                }

                var lineTotal = Math.Round(
                    product.Price * line.Quantity,
                    2,
                    MidpointRounding.AwayFromZero);

                var sale = new Sale
                {
                    ShiftId = shift.Id,
                    EmployeeId = employeeId,
                    ProductId = product.Id,
                    Kind = SaleKind.Product,
                    Description = $"{line.Quantity}× {product.Name}",
                    Quantity = line.Quantity,
                    UnitPrice = product.Price,
                    Total = lineTotal,
                    PaymentMethod = request.PaymentMethod,
                    CreatedAt = now,
                };
                db.Sales.Add(sale);
                createdSales.Add(sale);

                if (product.Stock is not null)
                {
                    product.Stock -= line.Quantity;
                }

                total += lineTotal;
            }

            AddAudit(db, employeeId, "venta-productos",
                $"{grouped.Sum(x => x.Quantity)} artículo(s) por {Money(total)} Bs.");
            await db.SaveChangesAsync(cancellationToken);
            changed = true;

            return OperationResult.Ok(
                $"Venta registrada: {Money(total)} Bs.",
                createdSales.FirstOrDefault()?.Id);
        }
        finally
        {
            _gate.Release();
            if (changed)
            {
                NotifyChanged();
            }
        }
    }

    /// <summary>
    /// Servicios sueltos (impresión, fotocopias, etc.). Se guardan como venta manual
    /// para que cuadren en el resumen del turno y aparezcan en el historial.
    /// </summary>
    public async Task<OperationResult> AddOtherServiceSaleAsync(
        OtherServiceSaleRequest request,
        int employeeId,
        CancellationToken cancellationToken = default)
    {
        var concept = request.Description?.Trim() ?? string.Empty;
        if (concept.Length == 0)
        {
            return OperationResult.Fail("Escribe el concepto del servicio.");
        }

        if (concept.Length > 200)
        {
            return OperationResult.Fail("El concepto es demasiado largo (máximo 200 caracteres).");
        }

        if (request.Amount <= 0)
        {
            return OperationResult.Fail("El monto debe ser mayor a cero.");
        }

        await _gate.WaitAsync(cancellationToken);
        var changed = false;
        try
        {
            await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);

            var shift = await db.Shifts.FirstOrDefaultAsync(
                x => x.EmployeeId == employeeId && x.Status == ShiftStatus.Open,
                cancellationToken);
            if (shift is null)
            {
                return OperationResult.Fail("Primero abre tu turno de caja.");
            }

            var sale = new Sale
            {
                ShiftId = shift.Id,
                EmployeeId = employeeId,
                Kind = SaleKind.Manual,
                Description = concept,
                Quantity = 1,
                UnitPrice = request.Amount,
                Total = request.Amount,
                PaymentMethod = request.PaymentMethod,
                CreatedAt = Now,
            };
            db.Sales.Add(sale);

            AddAudit(db, employeeId, "venta-servicio",
                $"{concept}: {Money(request.Amount)} Bs.");
            await db.SaveChangesAsync(cancellationToken);
            changed = true;

            return OperationResult.Ok(
                $"Servicio registrado: {Money(request.Amount)} Bs.",
                sale.Id);
        }
        finally
        {
            _gate.Release();
            if (changed)
            {
                NotifyChanged();
            }
        }
    }

    /// <summary>
    /// Anula unidades ya vendidas y deja constancia del motivo (por ejemplo, "estaba
    /// vencido"). La venta anulada deja de contar en la caja y se devuelve el stock.
    /// </summary>
    public async Task<OperationResult> VoidProductSaleAsync(
        ProductVoidRequest request,
        int employeeId,
        CancellationToken cancellationToken = default)
    {
        var reason = request.Reason?.Trim() ?? string.Empty;
        if (request.Quantity <= 0)
        {
            return OperationResult.Fail("Indica cuántas unidades quieres anular.");
        }

        if (string.IsNullOrWhiteSpace(reason))
        {
            return OperationResult.Fail("Escribe el motivo de la cancelación.");
        }

        await _gate.WaitAsync(cancellationToken);
        var changed = false;
        try
        {
            await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);

            var shift = await db.Shifts.FirstOrDefaultAsync(
                x => x.EmployeeId == employeeId && x.Status == ShiftStatus.Open,
                cancellationToken);
            if (shift is null)
            {
                return OperationResult.Fail("Primero abre tu turno de caja.");
            }

            var product = await db.Products
                .FirstOrDefaultAsync(x => x.Id == request.ProductId, cancellationToken);
            var productName = product?.Name ?? "Producto";

            var sales = await db.Sales
                .Where(x => x.ShiftId == shift.Id
                            && x.ProductId == request.ProductId
                            && x.Kind == SaleKind.Product
                            && !x.IsVoided)
                .OrderBy(x => request.SaleId.HasValue && x.Id != request.SaleId.Value ? 1 : 0)
                .ThenByDescending(x => x.CreatedAt)
                .ThenByDescending(x => x.Id)
                .ToListAsync(cancellationToken);

            if (sales.Sum(x => x.Quantity) < request.Quantity)
            {
                return OperationResult.Fail("No hay tantas unidades vendidas en este turno.");
            }

            var now = Now;
            var remaining = request.Quantity;
            decimal annulled = 0;

            foreach (var sale in sales)
            {
                if (remaining == 0)
                {
                    break;
                }

                var take = Math.Min(sale.Quantity, remaining);
                var amount = Math.Round(
                    sale.UnitPrice * take,
                    2,
                    MidpointRounding.AwayFromZero);

                if (take == sale.Quantity)
                {
                    sale.IsVoided = true;
                    sale.VoidReason = reason;
                    sale.VoidedAt = now;
                }
                else
                {
                    // Venta de varias unidades: se deja la parte vigente y se guarda
                    // la parte anulada como registro separado, con su motivo.
                    sale.Quantity -= take;
                    sale.Total = Math.Max(0, Math.Round(
                        sale.Total - amount,
                        2,
                        MidpointRounding.AwayFromZero));
                    sale.Description = $"{sale.Quantity}× {productName}";

                    db.Sales.Add(new Sale
                    {
                        ShiftId = shift.Id,
                        EmployeeId = employeeId,
                        ProductId = request.ProductId,
                        Kind = SaleKind.Product,
                        Description = $"Anulación: {take}× {productName}",
                        Quantity = take,
                        UnitPrice = sale.UnitPrice,
                        Total = amount,
                        PaymentMethod = sale.PaymentMethod,
                        CreatedAt = now,
                        IsVoided = true,
                        VoidReason = reason,
                        VoidedAt = now,
                    });
                }

                annulled += amount;
                remaining -= take;
            }

            if (product is not null && product.Stock is not null)
            {
                product.Stock += request.Quantity;
            }

            AddAudit(db, employeeId, "venta-producto-anulada",
                $"{request.Quantity}× {productName} por {Money(annulled)} Bs. Motivo: {reason}",
                null, null);
            await db.SaveChangesAsync(cancellationToken);
            changed = true;

            return OperationResult.Ok(
                $"Anuladas {request.Quantity} unidades de {productName} ({Money(annulled)} Bs). Motivo: {reason}");
        }
        finally
        {
            _gate.Release();
            if (changed)
            {
                NotifyChanged();
            }
        }
    }

    // ---------------------------------------------------------------------
    // Mantenimiento y control remoto
    // ---------------------------------------------------------------------

    public async Task<OperationResult> SetMaintenanceAsync(
        int resourceId,
        bool unlock,
        int employeeId,
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        var changed = false;
        try
        {
            await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);

            var current = await db.Employees
                .FirstOrDefaultAsync(x => x.Id == employeeId && x.IsActive, cancellationToken);
            if (current is null)
            {
                return OperationResult.Fail("No hay una persona de turno válida.");
            }

            if (current.Role != EmployeeRole.Owner)
            {
                return OperationResult.Fail(
                    "Solo el dueño puede autorizar o terminar el mantenimiento desde la central.");
            }

            var resource = await db.Resources.FirstOrDefaultAsync(x => x.Id == resourceId, cancellationToken);
            if (resource is null || resource.Type != ResourceType.Pc)
            {
                return OperationResult.Fail("Solo las PCs tienen agente y modo mantenimiento.");
            }

            if (unlock)
            {
                var hasSession = await db.Sessions.AnyAsync(
                    x => x.ResourceId == resourceId && x.Status == SessionStatus.Active,
                    cancellationToken);
                if (hasSession)
                {
                    return OperationResult.Fail("Finaliza la sesión activa antes de entrar en mantenimiento.");
                }

                if (!_agents.IsOnline(resourceId))
                {
                    return OperationResult.Fail("El agente de esa PC no está conectado.");
                }

                _maintenance[resourceId] = Now.AddMinutes(AgentDefaults.MaintenanceMinutes);
                var sent = await SendToResourceAsync(
                    resourceId,
                    new AgentCommand(
                        AgentCommandType.MaintenanceUnlock,
                        "Modo mantenimiento autorizado.",
                        MaintenanceMinutes: AgentDefaults.MaintenanceMinutes),
                    cancellationToken);

                if (!sent)
                {
                    _maintenance.TryRemove(resourceId, out _);
                    return OperationResult.Fail("No se pudo enviar la orden de mantenimiento.");
                }

                AddAudit(db, current.Id, "mantenimiento-desbloqueado",
                    $"{resource.Name} desbloqueada por {AgentDefaults.MaintenanceMinutes} min.", resource.Id);
                await db.SaveChangesAsync(cancellationToken);
                changed = true;

                return OperationResult.Ok(
                    $"{resource.Name} desbloqueada para mantenimiento por {AgentDefaults.MaintenanceMinutes} min.");
            }

            _maintenance.TryRemove(resourceId, out _);
            await SendToResourceAsync(
                resourceId,
                new AgentCommand(AgentCommandType.Lock, "Mantenimiento finalizado."),
                cancellationToken);

            AddAudit(db, current.Id, "mantenimiento-bloqueado", $"{resource.Name} bloqueada.", resource.Id);
            await db.SaveChangesAsync(cancellationToken);
            changed = true;

            return OperationResult.Ok($"{resource.Name} bloqueada de nuevo.");
        }
        finally
        {
            _gate.Release();
            if (changed)
            {
                NotifyChanged();
            }
        }
    }

    /// <summary>
    /// Activa o detiene el envío de pantalla de una PC. Las imágenes NO se guardan
    /// en disco: viven solo en memoria mientras la central está abierta.
    /// </summary>
    public async Task<OperationResult> SetScreenMonitoringAsync(
        int resourceId,
        bool enabled,
        int employeeId,
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        var changed = false;
        try
        {
            await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);

            var current = await db.Employees
                .FirstOrDefaultAsync(x => x.Id == employeeId && x.IsActive, cancellationToken);
            if (current is null)
            {
                return OperationResult.Fail("No hay una persona de turno válida.");
            }

            var resource = await db.Resources.FirstOrDefaultAsync(x => x.Id == resourceId, cancellationToken);
            if (resource is null || resource.Type != ResourceType.Pc)
            {
                return OperationResult.Fail("El monitoreo de pantalla solo está disponible en PCs con agente.");
            }

            if (!_agents.IsOnline(resourceId))
            {
                return OperationResult.Fail("El agente de esa PC no está conectado.");
            }

            var sent = await SendToResourceAsync(
                resourceId,
                new AgentCommand(
                    enabled ? AgentCommandType.StartMonitoring : AgentCommandType.StopMonitoring,
                    enabled ? "Monitoreo de pantalla iniciado." : "Monitoreo de pantalla detenido."),
                cancellationToken);

            if (!sent)
            {
                return OperationResult.Fail("No se pudo enviar la orden al agente.");
            }

            if (!enabled)
            {
                _screens.Clear(resourceId);
            }

            AddAudit(
                db,
                current.Id,
                enabled ? "monitoreo-iniciado" : "monitoreo-detenido",
                $"{resource.Name} · pantalla {resource.Code}",
                resource.Id);
            await db.SaveChangesAsync(cancellationToken);
            changed = true;

            return OperationResult.Ok(enabled
                ? $"Monitoreando la pantalla de {resource.Name}."
                : $"Monitoreo de {resource.Name} detenido.");
        }
        finally
        {
            _gate.Release();
            if (changed)
            {
                NotifyChanged();
            }
        }
    }

    public Task<OperationResult> RestartAgentAsync(int resourceId, int employeeId, CancellationToken cancellationToken = default)
        => SendPowerCommandAsync(resourceId, employeeId, AgentCommandType.Restart, "Reiniciando el equipo.", cancellationToken);

    public Task<OperationResult> ShutdownAgentAsync(int resourceId, int employeeId, CancellationToken cancellationToken = default)
        => SendPowerCommandAsync(resourceId, employeeId, AgentCommandType.Shutdown, "Apagando el equipo.", cancellationToken);

    public Task<OperationResult> SuspendAgentAsync(int resourceId, int employeeId, CancellationToken cancellationToken = default)
        => SendPowerCommandAsync(resourceId, employeeId, AgentCommandType.Suspend, "Suspendiendo el equipo.", cancellationToken);

    private async Task<OperationResult> SendPowerCommandAsync(
        int resourceId,
        int employeeId,
        AgentCommandType type,
        string message,
        CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        var changed = false;
        try
        {
            await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);

            var current = await db.Employees
                .FirstOrDefaultAsync(x => x.Id == employeeId && x.IsActive, cancellationToken);
            if (current is null)
            {
                return OperationResult.Fail("No hay una persona de turno válida.");
            }

            var resource = await db.Resources.FirstOrDefaultAsync(x => x.Id == resourceId, cancellationToken);
            if (resource is null || resource.Type != ResourceType.Pc)
            {
                return OperationResult.Fail("Solo las PCs tienen agente.");
            }

            var sent = await SendToResourceAsync(
                resourceId,
                new AgentCommand(type, message),
                cancellationToken);
            if (!sent)
            {
                return OperationResult.Fail("El agente no está conectado.");
            }

            var auditAction = type switch
            {
                AgentCommandType.Restart => "equipo-reiniciado",
                AgentCommandType.Suspend => "equipo-suspendido",
                _ => "equipo-apagado",
            };
            var confirmation = type switch
            {
                AgentCommandType.Restart => "Orden de reinicio enviada.",
                AgentCommandType.Suspend => "Orden de suspensión enviada.",
                _ => "Orden de apagado enviada.",
            };

            AddAudit(db, current.Id, auditAction, resource.Name, resource.Id);
            await db.SaveChangesAsync(cancellationToken);
            changed = true;

            return OperationResult.Ok(confirmation);
        }
        finally
        {
            _gate.Release();
            if (changed)
            {
                NotifyChanged();
            }
        }
    }

    // ---------------------------------------------------------------------
    // Configuración (dueño)
    // ---------------------------------------------------------------------

    public async Task<OperationResult> UpdateRatePlanAsync(
        RatePlanUpdateRequest request,
        int employeeId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
        {
            return OperationResult.Fail("La tarifa necesita un nombre.");
        }

        if (request.PricePerHour < 0 || request.MinimumMinutes < 0 ||
            request.BillingIncrementMinutes < 1 || request.GraceMinutes < 0)
        {
            return OperationResult.Fail("Revisa los valores de la tarifa.");
        }

        await _gate.WaitAsync(cancellationToken);
        var changed = false;
        try
        {
            await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
            var owner = await RequireOwnerAsync(db, employeeId, cancellationToken);
            if (owner is null)
            {
                return OperationResult.Fail("Solo el dueño puede cambiar tarifas.");
            }

            var plan = await db.RatePlans.FirstOrDefaultAsync(x => x.Id == request.Id, cancellationToken);
            if (plan is null)
            {
                return OperationResult.Fail("La tarifa no existe.");
            }

            plan.Name = request.Name.Trim();
            plan.PricePerHour = request.PricePerHour;
            plan.MinimumMinutes = request.MinimumMinutes;
            plan.BillingIncrementMinutes = request.BillingIncrementMinutes;
            plan.GraceMinutes = request.GraceMinutes;

            AddAudit(db, owner.Id, "tarifa-actualizada",
                $"{plan.Name}: {Money(plan.PricePerHour)} Bs/h, mínimo {plan.MinimumMinutes} min, bloques de {plan.BillingIncrementMinutes} min.");
            await db.SaveChangesAsync(cancellationToken);
            changed = true;

            return OperationResult.Ok("Tarifa actualizada. Las sesiones ya iniciadas conservan su precio anterior.");
        }
        finally
        {
            _gate.Release();
            if (changed)
            {
                NotifyChanged();
            }
        }
    }

    public async Task<OperationResult> UpsertResourceAsync(
        ResourceUpsertRequest request,
        int employeeId,
        CancellationToken cancellationToken = default)
    {
        var code = request.Code.Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(request.Name))
        {
            return OperationResult.Fail("El código y el nombre son obligatorios.");
        }

        if (code.Length > 20)
        {
            return OperationResult.Fail("El código no puede superar 20 caracteres.");
        }

        await _gate.WaitAsync(cancellationToken);
        var changed = false;
        try
        {
            await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
            var owner = await RequireOwnerAsync(db, employeeId, cancellationToken);
            if (owner is null)
            {
                return OperationResult.Fail("Solo el dueño puede administrar recursos.");
            }

            var plan = await db.RatePlans.FirstOrDefaultAsync(x => x.Id == request.RatePlanId, cancellationToken);
            if (plan is null)
            {
                return OperationResult.Fail("Selecciona una tarifa válida.");
            }

            if (plan.ResourceType != request.Type)
            {
                return OperationResult.Fail("La tarifa no corresponde al tipo de recurso.");
            }

            var duplicate = await db.Resources.AnyAsync(
                x => x.Code == code && x.Id != (request.Id ?? 0),
                cancellationToken);
            if (duplicate)
            {
                return OperationResult.Fail("Ya existe un recurso con ese código.");
            }

            Resource resource;
            if (request.Id is null)
            {
                var lastOrder = await db.Resources
                    .Where(x => x.Type == request.Type)
                    .MaxAsync(x => (int?)x.SortOrder, cancellationToken);

                resource = new Resource
                {
                    Code = code,
                    SortOrder = (lastOrder ?? -1) + 1,
                };
                db.Resources.Add(resource);
            }
            else
            {
                var existing = await db.Resources.FirstOrDefaultAsync(x => x.Id == request.Id, cancellationToken);
                if (existing is null)
                {
                    return OperationResult.Fail("El recurso no existe.");
                }

                var hasSession = await db.Sessions.AnyAsync(
                    x => x.ResourceId == existing.Id && x.Status == SessionStatus.Active,
                    cancellationToken);
                if (hasSession)
                {
                    return OperationResult.Fail("No puedes editar un recurso con una sesión activa.");
                }

                resource = existing;
                resource.Code = code;
            }

            resource.Name = request.Name.Trim();
            resource.Type = request.Type;
            resource.Section = request.Section;
            resource.IpAddress = string.IsNullOrWhiteSpace(request.IpAddress) ? null : request.IpAddress.Trim();
            resource.RatePlanId = plan.Id;
            resource.IsActive = request.IsActive;
            resource.Notes = request.Notes;

            AddAudit(db, owner.Id, request.Id is null ? "recurso-creado" : "recurso-actualizado",
                $"{resource.Code} · {resource.Name}", resource.Id);
            await db.SaveChangesAsync(cancellationToken);
            changed = true;

            return OperationResult.Ok("Recurso guardado.", resource.Id);
        }
        finally
        {
            _gate.Release();
            if (changed)
            {
                NotifyChanged();
            }
        }
    }

    public async Task<OperationResult> CreateResourceQuickAsync(
        QuickResourceRequest request,
        int employeeId,
        CancellationToken cancellationToken = default)
    {
        var name = (request.Name ?? string.Empty).Trim();
        if (name.Length < 2)
        {
            return OperationResult.Fail("El nombre del equipo debe tener al menos 2 caracteres.");
        }

        if (name.Length > 80)
        {
            return OperationResult.Fail("El nombre del equipo no puede superar los 80 caracteres.");
        }

        if (request.RatePlanId is null && request.PricePerHour is null)
        {
            return OperationResult.Fail("Indica una tarifa o un precio por hora.");
        }

        if (request.PricePerHour is < 0)
        {
            return OperationResult.Fail("El precio por hora no puede ser negativo.");
        }

        await _gate.WaitAsync(cancellationToken);
        var changed = false;
        try
        {
            await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
            var owner = await RequireOwnerAsync(db, employeeId, cancellationToken);
            if (owner is null)
            {
                return OperationResult.Fail("Solo el dueño puede agregar equipos.");
            }

            RatePlan? plan = null;
            if (request.RatePlanId is int planId)
            {
                plan = await db.RatePlans
                    .FirstOrDefaultAsync(x => x.Id == planId && x.IsActive, cancellationToken);
                if (plan is null)
                {
                    return OperationResult.Fail("Selecciona una tarifa válida.");
                }

                if (plan.ResourceType != request.Type)
                {
                    return OperationResult.Fail("La tarifa no corresponde al tipo de equipo.");
                }
            }

            if (plan is null)
            {
                var price = request.PricePerHour ?? 0m;
                var rateName = name;
                var suffix = 2;
                while (await db.RatePlans.AnyAsync(
                           x => x.ResourceType == request.Type && x.Name == rateName,
                           cancellationToken))
                {
                    rateName = $"{name} {suffix++}";
                }

                plan = new RatePlan
                {
                    Name = rateName,
                    ResourceType = request.Type,
                    PricePerHour = price,
                    MinimumMinutes = 30,
                    BillingIncrementMinutes = 30,
                    GraceMinutes = 0,
                    IsActive = true,
                };
                db.RatePlans.Add(plan);
                await db.SaveChangesAsync(cancellationToken);
            }

            var prefix = request.Type switch
            {
                ResourceType.Pc => "PC",
                ResourceType.Billar => "BILLAR",
                _ => "PS5",
            };

            var existingCodes = await db.Resources
                .Where(x => x.Type == request.Type)
                .Select(x => x.Code)
                .ToListAsync(cancellationToken);

            var maxNumber = 0;
            foreach (var existing in existingCodes)
            {
                var suffix = existing.StartsWith(prefix + "-", StringComparison.OrdinalIgnoreCase)
                    ? existing[(prefix.Length + 1)..]
                    : null;
                if (suffix is not null && int.TryParse(suffix, out var number) && number > maxNumber)
                {
                    maxNumber = number;
                }
            }

            var code = $"{prefix}-{maxNumber + 1}";
            while (await db.Resources.AnyAsync(x => x.Code == code, cancellationToken))
            {
                maxNumber++;
                code = $"{prefix}-{maxNumber + 1}";
            }

            var lastOrder = await db.Resources
                .Where(x => x.Type == request.Type)
                .MaxAsync(x => (int?)x.SortOrder, cancellationToken) ?? -1;

            var resource = new Resource
            {
                Code = code,
                Name = name,
                Type = request.Type,
                Section = ResourceSection.General,
                RatePlanId = plan.Id,
                SortOrder = lastOrder + 1,
                IsActive = true,
            };

            db.Resources.Add(resource);
            AddAudit(db, owner.Id, "recurso-creado",
                $"{resource.Code} · {resource.Name} · {plan.Name} ({Money(plan.PricePerHour)}/h)",
                resource.Id);
            await db.SaveChangesAsync(cancellationToken);
            changed = true;

            return OperationResult.Ok(
                $"Equipo «{name}» agregado con la tarifa «{plan.Name}» ({Money(plan.PricePerHour)}/h).",
                resource.Id);
        }
        finally
        {
            _gate.Release();
            if (changed)
            {
                NotifyChanged();
            }
        }
    }

    public async Task<OperationResult> DeleteResourceAsync(
        int resourceId,
        int employeeId,
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        var changed = false;
        try
        {
            await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
            var owner = await RequireOwnerAsync(db, employeeId, cancellationToken);
            if (owner is null)
            {
                return OperationResult.Fail("Solo el dueño puede administrar recursos.");
            }

            var resource = await db.Resources.FirstOrDefaultAsync(x => x.Id == resourceId, cancellationToken);
            if (resource is null)
            {
                return OperationResult.Fail("El recurso no existe.");
            }

            var hasActiveSession = await db.Sessions.AnyAsync(
                x => x.ResourceId == resourceId && x.Status == SessionStatus.Active,
                cancellationToken);
            if (hasActiveSession)
            {
                return OperationResult.Fail(
                    "No puedes eliminar un recurso con una sesión activa. Finaliza la sesión primero.");
            }

            var hasHistory = await db.Sessions.AnyAsync(
                x => x.ResourceId == resourceId,
                cancellationToken);

            if (hasHistory)
            {
                resource.IsActive = false;
                AddAudit(db, owner.Id, "recurso-desactivado",
                    $"{resource.Code} · {resource.Name}", resource.Id);
                await db.SaveChangesAsync(cancellationToken);
                changed = true;

                return OperationResult.Ok(
                    "El recurso tiene historial de sesiones, así que se desactivó y ya no aparece en operación.");
            }

            db.Resources.Remove(resource);
            AddAudit(db, owner.Id, "recurso-eliminado",
                $"{resource.Code} · {resource.Name}");
            await db.SaveChangesAsync(cancellationToken);
            changed = true;

            return OperationResult.Ok("Recurso eliminado.");
        }
        finally
        {
            _gate.Release();
            if (changed)
            {
                NotifyChanged();
            }
        }
    }

    public async Task<OperationResult> UpsertProductAsync(
        ProductUpsertRequest request,
        int employeeId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.Name) || request.Price < 0 || request.Stock < 0)
        {
            return OperationResult.Fail("Revisa el nombre, precio y stock.");
        }

        // La descarga o copia de la imagen se hace fuera del candado para no frenar
        // las ventas y sesiones mientras se resuelve un archivo grande o una URL.
        var image = await _images.NormalizeAsync(request.ImageSource, cancellationToken);
        if (!image.Success)
        {
            return OperationResult.Fail(image.Message);
        }

        await _gate.WaitAsync(cancellationToken);
        var changed = false;
        try
        {
            await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
            var owner = await RequireOwnerAsync(db, employeeId, cancellationToken);
            if (owner is null)
            {
                return OperationResult.Fail("Solo el dueño puede administrar productos.");
            }

            Product product;
            if (request.Id is null)
            {
                product = new Product();
                db.Products.Add(product);
            }
            else
            {
                var existing = await db.Products.FirstOrDefaultAsync(x => x.Id == request.Id, cancellationToken);
                if (existing is null)
                {
                    return OperationResult.Fail("El producto no existe.");
                }

                product = existing;
            }

            var previousImage = product.ImageSource;

            product.Name = request.Name.Trim();
            product.Category = request.Category;
            product.Price = request.Price;
            product.Stock = request.Stock;
            // El dueño define aquí la cantidad predeterminada: al cerrar un turno, el
            // stock vuelve a este número aunque los empleados lo hayan cambiado o vendido.
            product.BaseStock = request.Stock;
            product.IsActive = request.IsActive;
            product.ImageSource = image.ImageSource;

            AddAudit(db, owner.Id, request.Id is null ? "producto-creado" : "producto-actualizado",
                product.Name, null, null);
            await db.SaveChangesAsync(cancellationToken);
            changed = true;

            if (!string.Equals(previousImage, product.ImageSource, StringComparison.OrdinalIgnoreCase))
            {
                _images.DeleteManaged(previousImage);
            }

            return OperationResult.Ok("Producto guardado.", product.Id);
        }
        finally
        {
            _gate.Release();
            if (changed)
            {
                NotifyChanged();
            }
        }
    }

    public async Task<OperationResult> UpdateQrPaymentImageAsync(
        string? imageSource,
        int employeeId,
        CancellationToken cancellationToken = default)
    {
        // La imagen se descarga o copia fuera del candado para no bloquear ventas.
        var image = await _images.NormalizeAsync(imageSource, cancellationToken);
        if (!image.Success)
        {
            return OperationResult.Fail(image.Message);
        }

        await _gate.WaitAsync(cancellationToken);
        var changed = false;
        try
        {
            await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
            var owner = await RequireOwnerAsync(db, employeeId, cancellationToken);
            if (owner is null)
            {
                return OperationResult.Fail("Solo el dueño puede cambiar la imagen del QR.");
            }

            var setting = await db.Settings
                .FirstOrDefaultAsync(x => x.Key == SettingKeys.QrPaymentImage, cancellationToken);

            if (setting is null)
            {
                setting = new AppSetting { Key = SettingKeys.QrPaymentImage };
                db.Settings.Add(setting);
            }

            var previous = setting.Value;
            setting.Value = image.ImageSource ?? string.Empty;

            AddAudit(db, owner.Id, "qr-actualizado",
                string.IsNullOrWhiteSpace(setting.Value)
                    ? "Imagen del QR quitada."
                    : "Imagen del QR actualizada.",
                null,
                null);

            await db.SaveChangesAsync(cancellationToken);
            changed = true;

            if (!string.Equals(previous, setting.Value, StringComparison.OrdinalIgnoreCase))
            {
                _images.DeleteManaged(previous);
            }

            return OperationResult.Ok(string.IsNullOrWhiteSpace(setting.Value)
                ? "Imagen del QR quitada."
                : "Imagen del QR guardada. Se mostrará al cobrar por QR.");
        }
        finally
        {
            _gate.Release();
            if (changed)
            {
                NotifyChanged();
            }
        }
    }

    public async Task<OperationResult> UpdateLogoImageAsync(
        string? imageSource,
        int employeeId,
        CancellationToken cancellationToken = default)
    {
        // La imagen se copia fuera del candado para no bloquear ventas.
        var image = await _images.NormalizeAsync(imageSource, cancellationToken);
        if (!image.Success)
        {
            return OperationResult.Fail(image.Message);
        }

        await _gate.WaitAsync(cancellationToken);
        var changed = false;
        try
        {
            await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
            var owner = await RequireOwnerAsync(db, employeeId, cancellationToken);
            if (owner is null)
            {
                return OperationResult.Fail("Solo el dueño puede cambiar el logo del negocio.");
            }

            var setting = await db.Settings
                .FirstOrDefaultAsync(x => x.Key == SettingKeys.LogoImage, cancellationToken);

            if (setting is null)
            {
                setting = new AppSetting { Key = SettingKeys.LogoImage };
                db.Settings.Add(setting);
            }

            var previous = setting.Value;
            setting.Value = image.ImageSource ?? string.Empty;

            AddAudit(db, owner.Id, "logo-actualizado",
                "Cambio de logo solicitado; el logo fijo Zona Gamer se reaplica al iniciar.",
                null,
                null);

            await db.SaveChangesAsync(cancellationToken);
            changed = true;

            if (!string.Equals(previous, setting.Value, StringComparison.OrdinalIgnoreCase))
            {
                _images.DeleteManaged(previous);
            }

            return OperationResult.Ok(
                "Cambio registrado, pero el logo Zona Gamer es fijo y se aplica solo en el próximo arranque.");
        }
        finally
        {
            _gate.Release();
            if (changed)
            {
                NotifyChanged();
            }
        }
    }

    public async Task<OperationResult> UpdateAlarmSoundAsync(
        string? soundSource,
        int employeeId,
        CancellationToken cancellationToken = default)
    {
        // El audio se copia fuera del candado para no bloquear ventas.
        var sound = await _sounds.NormalizeAsync(soundSource, cancellationToken);
        if (!sound.Success)
        {
            return OperationResult.Fail(sound.Message);
        }

        await _gate.WaitAsync(cancellationToken);
        var changed = false;
        try
        {
            await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
            var owner = await RequireOwnerAsync(db, employeeId, cancellationToken);
            if (owner is null)
            {
                return OperationResult.Fail("Solo el dueño puede cambiar el sonido de la alarma.");
            }

            var setting = await db.Settings
                .FirstOrDefaultAsync(x => x.Key == SettingKeys.AlarmSoundFile, cancellationToken);

            if (setting is null)
            {
                setting = new AppSetting { Key = SettingKeys.AlarmSoundFile };
                db.Settings.Add(setting);
            }

            var previous = setting.Value;
            setting.Value = sound.SoundSource ?? string.Empty;

            AddAudit(db, owner.Id, "alarma-actualizada",
                string.IsNullOrWhiteSpace(setting.Value)
                    ? "Sonido de alarma restablecido al timbre por defecto."
                    : "Sonido de alarma actualizado.",
                null,
                null);

            await db.SaveChangesAsync(cancellationToken);
            changed = true;

            if (!string.Equals(previous, setting.Value, StringComparison.OrdinalIgnoreCase))
            {
                _sounds.DeleteManaged(previous);
            }

            return OperationResult.Ok(string.IsNullOrWhiteSpace(setting.Value)
                ? "Sonido restablecido. La alarma usará el timbre por defecto."
                : "Sonido guardado. Se reproducirá cuando un billar o consola agote su tiempo.");
        }
        finally
        {
            _gate.Release();
            if (changed)
            {
                NotifyChanged();
            }
        }
    }

    public async Task<OperationResult> ChangePasswordAsync(
        ChangePasswordRequest request,
        int employeeId,
        CancellationToken cancellationToken = default)
    {
        if (request.NewPassword.Length < 4)
        {
            return OperationResult.Fail("La nueva contraseña debe tener al menos 4 caracteres.");
        }

        await _gate.WaitAsync(cancellationToken);
        var changed = false;
        try
        {
            await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
            var owner = await RequireOwnerAsync(db, employeeId, cancellationToken);
            if (owner is null)
            {
                return OperationResult.Fail("Solo el dueño puede cambiar contraseñas.");
            }

            var ownerHash = await db.Settings
                .Where(x => x.Key == SettingKeys.OwnerPasswordHash)
                .Select(x => x.Value)
                .FirstOrDefaultAsync(cancellationToken);

            if (!PasswordHasher.Verify(request.CurrentPassword, ownerHash))
            {
                return OperationResult.Fail("Tu contraseña de dueño no es correcta.");
            }

            var key = request.OwnerPassword
                ? SettingKeys.OwnerPasswordHash
                : SettingKeys.StaffPasswordHash;

            var setting = await db.Settings.FirstOrDefaultAsync(x => x.Key == key, cancellationToken);
            if (setting is null)
            {
                return OperationResult.Fail("No se encontró la configuración de contraseña.");
            }

            setting.Value = PasswordHasher.Hash(request.NewPassword);
            AddAudit(db, owner.Id, "password-cambiada",
                request.OwnerPassword ? "Contraseña del dueño." : "Contraseña compartida del personal.");
            await db.SaveChangesAsync(cancellationToken);
            changed = true;

            return OperationResult.Ok("Contraseña actualizada.");
        }
        finally
        {
            _gate.Release();
            if (changed)
            {
                NotifyChanged();
            }
        }
    }

    // ---------------------------------------------------------------------
    // Perfiles de empleados
    // ---------------------------------------------------------------------

    public async Task<OperationResult> CreateEmployeeAsync(
        string displayName,
        int employeeId,
        CancellationToken cancellationToken = default)
    {
        var name = (displayName ?? string.Empty).Trim();
        if (name.Length < 2)
        {
            return OperationResult.Fail("El nombre del perfil debe tener al menos 2 caracteres.");
        }

        if (name.Length > 80)
        {
            return OperationResult.Fail("El nombre del perfil no puede superar los 80 caracteres.");
        }

        await _gate.WaitAsync(cancellationToken);
        var changed = false;
        try
        {
            await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
            var owner = await RequireOwnerAsync(db, employeeId, cancellationToken);
            if (owner is null)
            {
                return OperationResult.Fail("Solo el dueño puede crear perfiles.");
            }

            var normalized = name.ToLower();
            var exists = await db.Employees
                .AnyAsync(x => x.DisplayName.ToLower() == normalized, cancellationToken);
            if (exists)
            {
                return OperationResult.Fail("Ya existe un perfil con ese nombre. Usa otro nombre.");
            }

            var lastOrder = await db.Employees
                .MaxAsync(x => (int?)x.SortOrder, cancellationToken) ?? 0;

            var employee = new Employee
            {
                DisplayName = name,
                Role = EmployeeRole.Staff,
                SortOrder = lastOrder + 1,
                IsActive = true,
            };

            db.Employees.Add(employee);
            AddAudit(db, owner.Id, "perfil-creado", $"Perfil «{name}» creado.");
            await db.SaveChangesAsync(cancellationToken);
            changed = true;

            return OperationResult.Ok(
                $"Perfil «{name}» creado. Entra con la contraseña del personal.",
                employee.Id);
        }
        finally
        {
            _gate.Release();
            if (changed)
            {
                NotifyChanged();
            }
        }
    }

    /// <summary>
    /// Actualiza el nombre y/o la foto del perfil. Cada empleado puede editar su propia
    /// foto; el nombre y los perfiles ajenos son decisión del dueño.
    /// </summary>
    public async Task<OperationResult> UpdateEmployeeProfileAsync(
        EmployeeProfileUpdateRequest request,
        int employeeId,
        CancellationToken cancellationToken = default)
    {
        var name = (request.DisplayName ?? string.Empty).Trim();
        if (name.Length < 2)
        {
            return OperationResult.Fail("El nombre del perfil debe tener al menos 2 caracteres.");
        }

        if (name.Length > 80)
        {
            return OperationResult.Fail("El nombre del perfil no puede superar los 80 caracteres.");
        }

        var photo = string.IsNullOrWhiteSpace(request.PhotoSource)
            ? null
            : request.PhotoSource.Trim();
        var image = await _images.NormalizeAsync(photo, cancellationToken);
        if (!image.Success)
        {
            return OperationResult.Fail(image.Message);
        }

        await _gate.WaitAsync(cancellationToken);
        var changed = false;
        try
        {
            await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
            var current = await db.Employees
                .FirstOrDefaultAsync(x => x.Id == employeeId && x.IsActive, cancellationToken);
            if (current is null)
            {
                return OperationResult.Fail("Tu perfil ya no está activo.");
            }

            var isOwner = current.Role == EmployeeRole.Owner;
            var target = await db.Employees
                .FirstOrDefaultAsync(x => x.Id == request.EmployeeId, cancellationToken);
            if (target is null)
            {
                return OperationResult.Fail("Ese perfil ya no existe.");
            }

            if (target.Id != employeeId && !isOwner)
            {
                return OperationResult.Fail("Solo el dueño puede editar el perfil de otra persona.");
            }

            var nameChanged = !string.Equals(target.DisplayName, name, StringComparison.Ordinal);
            if (nameChanged && !isOwner)
            {
                return OperationResult.Fail("Solo el dueño puede cambiar el nombre del perfil.");
            }

            if (nameChanged)
            {
                var normalized = name.ToLower();
                var exists = await db.Employees.AnyAsync(
                    x => x.Id != target.Id && x.DisplayName.ToLower() == normalized,
                    cancellationToken);
                if (exists)
                {
                    return OperationResult.Fail("Ya existe un perfil con ese nombre. Usa otro nombre.");
                }
            }

            var previousPhoto = target.PhotoSource;
            target.DisplayName = name;
            target.PhotoSource = image.ImageSource;

            AddAudit(db, current.Id, "perfil-actualizado",
                $"Perfil «{name}» actualizado" +
                (image.ImageSource is null ? " (sin foto)." : " con foto."));

            await db.SaveChangesAsync(cancellationToken);
            changed = true;

            if (!string.Equals(previousPhoto, target.PhotoSource, StringComparison.OrdinalIgnoreCase))
            {
                _images.DeleteManaged(previousPhoto);
            }

            return OperationResult.Ok(
                $"Perfil «{name}» actualizado. Los cambios ya se ven en el sistema.");
        }
        finally
        {
            _gate.Release();
            if (changed)
            {
                NotifyChanged();
            }
        }
    }

    public async Task<OperationResult> RemoveEmployeeAsync(
        int targetEmployeeId,
        int employeeId,
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        var changed = false;
        try
        {
            await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
            var owner = await RequireOwnerAsync(db, employeeId, cancellationToken);
            if (owner is null)
            {
                return OperationResult.Fail("Solo el dueño puede eliminar perfiles.");
            }

            var target = await db.Employees
                .FirstOrDefaultAsync(x => x.Id == targetEmployeeId, cancellationToken);
            if (target is null)
            {
                return OperationResult.Fail("Ese perfil ya no existe.");
            }

            if (target.Role == EmployeeRole.Owner)
            {
                return OperationResult.Fail("El perfil del dueño no se puede eliminar.");
            }

            var hasOpenShift = await db.Shifts.AnyAsync(
                x => x.EmployeeId == target.Id && x.Status == ShiftStatus.Open,
                cancellationToken);
            if (hasOpenShift)
            {
                return OperationResult.Fail(
                    $"{target.DisplayName} tiene un turno abierto. Ciérralo antes de eliminar el perfil.");
            }

            var hasActiveSession = await db.Sessions.AnyAsync(
                x => x.EmployeeId == target.Id && x.Status == SessionStatus.Active,
                cancellationToken);
            if (hasActiveSession)
            {
                return OperationResult.Fail(
                    $"{target.DisplayName} tiene una sesión activa. Finalízala antes de eliminar el perfil.");
            }

            var hasHistory =
                await db.Shifts.AnyAsync(x => x.EmployeeId == target.Id, cancellationToken) ||
                await db.Sessions.AnyAsync(x => x.EmployeeId == target.Id, cancellationToken) ||
                await db.Sales.AnyAsync(x => x.EmployeeId == target.Id, cancellationToken) ||
                await db.CashMovements.AnyAsync(x => x.EmployeeId == target.Id, cancellationToken);

            AddAudit(db, owner.Id,
                hasHistory ? "perfil-desactivado" : "perfil-eliminado",
                hasHistory
                    ? $"Perfil «{target.DisplayName}» desactivado; se conserva su historial."
                    : $"Perfil «{target.DisplayName}» eliminado.");

            if (hasHistory)
            {
                target.IsActive = false;
                await db.SaveChangesAsync(cancellationToken);
                changed = true;
                return OperationResult.Ok(
                    $"Perfil «{target.DisplayName}» desactivado. Su historial se conserva y ya no aparece en el acceso.");
            }

            db.Employees.Remove(target);
            await db.SaveChangesAsync(cancellationToken);
            changed = true;
            return OperationResult.Ok($"Perfil «{target.DisplayName}» eliminado.");
        }
        finally
        {
            _gate.Release();
            if (changed)
            {
                NotifyChanged();
            }
        }
    }

    /// <summary>
    /// Borra un perfil y todo su historial asociado. Se usa para corregir perfiles
    /// creados por error (por ejemplo, un nombre mal escrito).
    /// </summary>
    public async Task<OperationResult> PurgeEmployeeAsync(
        int targetEmployeeId,
        int employeeId,
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        var changed = false;
        try
        {
            await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
            var owner = await RequireOwnerAsync(db, employeeId, cancellationToken);
            if (owner is null)
            {
                return OperationResult.Fail("Solo el dueño puede eliminar perfiles definitivamente.");
            }

            var target = await db.Employees
                .FirstOrDefaultAsync(x => x.Id == targetEmployeeId, cancellationToken);
            if (target is null)
            {
                return OperationResult.Fail("Ese perfil ya no existe.");
            }

            if (target.Role == EmployeeRole.Owner)
            {
                return OperationResult.Fail("El perfil del dueño no se puede eliminar.");
            }

            if (await db.Shifts.AnyAsync(
                    x => x.EmployeeId == target.Id && x.Status == ShiftStatus.Open,
                    cancellationToken))
            {
                return OperationResult.Fail(
                    $"{target.DisplayName} tiene un turno abierto. Ciérralo antes de eliminar el perfil.");
            }

            if (await db.Sessions.AnyAsync(
                    x => x.EmployeeId == target.Id && x.Status == SessionStatus.Active,
                    cancellationToken))
            {
                return OperationResult.Fail(
                    $"{target.DisplayName} tiene una sesión activa. Finalízala antes de eliminar el perfil.");
            }

            var shiftIds = await db.Shifts
                .Where(x => x.EmployeeId == target.Id)
                .Select(x => x.Id)
                .ToListAsync(cancellationToken);

            var sessions = await db.Sessions
                .Where(x => x.EmployeeId == target.Id || shiftIds.Contains(x.ShiftId))
                .ToListAsync(cancellationToken);
            var sessionIds = sessions.Select(x => x.Id).ToList();

            var sales = await db.Sales
                .Where(x => x.EmployeeId == target.Id ||
                            shiftIds.Contains(x.ShiftId) ||
                            (x.SessionId != null && sessionIds.Contains(x.SessionId.Value)))
                .ToListAsync(cancellationToken);

            var movements = await db.CashMovements
                .Where(x => x.EmployeeId == target.Id || shiftIds.Contains(x.ShiftId))
                .ToListAsync(cancellationToken);

            var shifts = await db.Shifts
                .Where(x => shiftIds.Contains(x.Id))
                .ToListAsync(cancellationToken);

            AddAudit(db, owner.Id, "perfil-eliminado",
                $"Perfil «{target.DisplayName}» eliminado definitivamente junto con su historial.");

            db.Sales.RemoveRange(sales);
            db.CashMovements.RemoveRange(movements);
            db.Sessions.RemoveRange(sessions);
            db.Shifts.RemoveRange(shifts);
            db.Employees.Remove(target);

            await db.SaveChangesAsync(cancellationToken);
            changed = true;

            return OperationResult.Ok(
                $"Perfil «{target.DisplayName}» eliminado definitivamente junto con su historial.");
        }
        finally
        {
            _gate.Release();
            if (changed)
            {
                NotifyChanged();
            }
        }
    }

    public async Task<OperationResult> ReactivateEmployeeAsync(
        int targetEmployeeId,
        int employeeId,
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        var changed = false;
        try
        {
            await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
            var owner = await RequireOwnerAsync(db, employeeId, cancellationToken);
            if (owner is null)
            {
                return OperationResult.Fail("Solo el dueño puede reactivar perfiles.");
            }

            var target = await db.Employees
                .FirstOrDefaultAsync(x => x.Id == targetEmployeeId, cancellationToken);
            if (target is null)
            {
                return OperationResult.Fail("Ese perfil ya no existe.");
            }

            if (target.IsActive)
            {
                return OperationResult.Ok($"El perfil «{target.DisplayName}» ya está activo.");
            }

            target.IsActive = true;
            AddAudit(db, owner.Id, "perfil-reactivado", $"Perfil «{target.DisplayName}» reactivado.");
            await db.SaveChangesAsync(cancellationToken);
            changed = true;

            return OperationResult.Ok(
                $"Perfil «{target.DisplayName}» reactivado. Ya puede entrar con la contraseña del personal.");
        }
        finally
        {
            _gate.Release();
            if (changed)
            {
                NotifyChanged();
            }
        }
    }

    // ---------------------------------------------------------------------
    // Consultas
    // ---------------------------------------------------------------------

    public async Task<CentralSnapshot> GetSnapshotAsync(
        int? employeeId,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);

        var now = Now;
        var resources = await db.Resources
            .AsNoTracking()
            .Include(x => x.RatePlan)
            .OrderBy(x => x.Type)
            .ThenBy(x => x.SortOrder)
            .ToListAsync(cancellationToken);

        var activeSessions = await db.Sessions
            .AsNoTracking()
            .Include(x => x.Employee)
            .Where(x => x.Status == SessionStatus.Active)
            .ToListAsync(cancellationToken);

        var employees = await db.Employees
            .AsNoTracking()
            .OrderBy(x => x.SortOrder)
            .ThenBy(x => x.DisplayName)
            .ToListAsync(cancellationToken);

        var rates = await db.RatePlans
            .AsNoTracking()
            .OrderBy(x => x.Id)
            .ToListAsync(cancellationToken);

        var products = await db.Products
            .AsNoTracking()
            .OrderBy(x => x.Category)
            .ThenBy(x => x.SortOrder)
            .ToListAsync(cancellationToken);

        var settings = await db.Settings
            .AsNoTracking()
            .ToDictionaryAsync(x => x.Key, x => x.Value, cancellationToken);

        var currentEmployee = employeeId is null
            ? null
            : employees.FirstOrDefault(x => x.Id == employeeId.Value);

        var isOwner = currentEmployee?.Role == EmployeeRole.Owner;

        IQueryable<Shift> shiftQuery = db.Shifts
            .AsNoTracking()
            .Include(x => x.Employee)
            .Include(x => x.Sales)
            .Include(x => x.Movements);

        if (currentEmployee is null)
        {
            shiftQuery = shiftQuery.Where(x => false);
        }
        else if (!isOwner)
        {
            shiftQuery = shiftQuery.Where(x => x.EmployeeId == currentEmployee.Id);
        }

        var recentShifts = await shiftQuery
            .OrderByDescending(x => x.OpenedAt)
            .Take(5)
            .ToListAsync(cancellationToken);

        Shift? currentShift = null;
        if (currentEmployee is not null)
        {
            currentShift = await db.Shifts
                .AsNoTracking()
                .Include(x => x.Employee)
                .Include(x => x.Sales)
                .Include(x => x.Movements)
                .FirstOrDefaultAsync(
                    x => x.EmployeeId == currentEmployee.Id && x.Status == ShiftStatus.Open,
                    cancellationToken);
        }

        // Cada venta viva del turno abierto es una casilla «Vendí» de la tabla.
        var productSalesInShift = currentShift?.Sales
            .Where(x => !x.IsVoided && x.Kind == SaleKind.Product && x.ProductId is not null)
            .OrderBy(x => x.CreatedAt)
            .ThenBy(x => x.Id)
            .GroupBy(x => x.ProductId!.Value)
            .ToDictionary(
                x => x.Key,
                x => (IReadOnlyList<ProductSaleView>)x.Select(s => new ProductSaleView(
                        s.Id,
                        s.Total,
                        s.CreatedAt))
                    .ToList())
            ?? new Dictionary<int, IReadOnlyList<ProductSaleView>>();

        var soldByProduct = currentShift?.Sales
            .Where(x => !x.IsVoided && x.Kind == SaleKind.Product && x.ProductId is not null)
            .GroupBy(x => x.ProductId!.Value)
            .ToDictionary(x => x.Key, x => x.Sum(s => s.Quantity))
            ?? new Dictionary<int, int>();

        // Detalle del turno abierto: desglose PC/billar/consolas e historial de lo ocurrido.
        var currentShiftDetail = currentShift is null
            ? null
            : await BuildShiftDetailAsync(db, currentShift, products, cancellationToken);

        var sessionsByResource = activeSessions
            .GroupBy(x => x.ResourceId)
            .ToDictionary(x => x.Key, x => x.First());

        var resourceViews = new List<ResourceView>(resources.Count);
        foreach (var resource in resources)
        {
            sessionsByResource.TryGetValue(resource.Id, out var session);
            var online = _agents.IsOnline(resource.Id);
            var maintenance = _maintenance.TryGetValue(resource.Id, out var until) && until > now;

            ResourceLiveStatus status;
            if (maintenance)
            {
                status = ResourceLiveStatus.Maintenance;
            }
            else if (session is not null)
            {
                status = ResourceLiveStatus.InUse;
            }
            else if (resource.HasAgent)
            {
                status = online ? ResourceLiveStatus.Locked : ResourceLiveStatus.Offline;
            }
            else
            {
                status = ResourceLiveStatus.Available;
            }

            var quote = session is null ? null : SessionChargeCalculator.Calculate(session, now);

            resourceViews.Add(new ResourceView(
                resource.Id,
                resource.Code,
                resource.Name,
                resource.Type,
                resource.Section,
                resource.IpAddress,
                resource.IsActive,
                online,
                status,
                session?.Id,
                session?.Mode,
                session?.StartedAt,
                session?.PlannedEndAt,
                session?.PlannedMinutes,
                session?.PrepaidAmount ?? 0m,
                quote?.ElapsedMinutes ?? 0,
                quote?.BillableMinutes ?? 0,
                quote?.TotalCharge ?? 0m,
                quote?.ExtraDue ?? 0m,
                session?.Employee?.DisplayName,
                resource.RatePlanId,
                session?.RatePlanName ?? resource.RatePlan?.Name,
                session?.PricePerHour ?? resource.RatePlan?.PricePerHour ?? 0m,
                session?.MinimumMinutes ?? resource.RatePlan?.MinimumMinutes ?? 30,
                session?.BillingIncrementMinutes ?? resource.RatePlan?.BillingIncrementMinutes ?? 30,
                _agents.Get(resource.Id)?.LastSeenAt ?? resource.LastSeenAt,
                resource.Notes,
                session?.ControllerCount ?? 1));
        }

        var port = int.TryParse(settings.GetValueOrDefault(SettingKeys.Port), out var parsedPort)
            ? parsedPort
            : AgentDefaults.DefaultPort;

        var network = new NetworkInfo(
            Environment.MachineName,
            NetworkInfoProvider.GetLocalIPv4Addresses(),
            port,
            settings.GetValueOrDefault(SettingKeys.AgentKey) ?? string.Empty,
            AppPaths.DatabasePath,
            _agents.OnlineCount);

        return new CentralSnapshot(
            now,
            isOwner,
            currentEmployee is null ? null : ToEmployeeView(currentEmployee),
            currentShift is null ? null : ToView(BuildSummary(currentShift)),
            resourceViews,
            employees.Select(ToEmployeeView).ToList(),
            rates.Select(x => new RatePlanView(
                    x.Id,
                    x.Name,
                    x.ResourceType,
                    x.PricePerHour,
                    x.MinimumMinutes,
                    x.BillingIncrementMinutes,
                    x.GraceMinutes,
                    resources.Count(r => r.RatePlanId == x.Id)))
                .ToList(),
            products.Select(x => new ProductView(
                    x.Id,
                    x.Name,
                    x.Category,
                    x.Price,
                    x.Stock,
                    x.IsActive,
                    x.ImageSource,
                    soldByProduct.GetValueOrDefault(x.Id),
                    productSalesInShift.GetValueOrDefault(x.Id, [])))
                .ToList(),
            recentShifts.Select(x => ToView(BuildSummary(x))).ToList(),
            _agents.OnlineCount,
            resources.Count(x => x.HasAgent && x.IsActive),
            network,
            settings.GetValueOrDefault(SettingKeys.QrPaymentImage),
            settings.GetValueOrDefault(SettingKeys.AlarmSoundFile),
            settings.GetValueOrDefault(SettingKeys.LogoImage),
            currentShiftDetail);
    }

    /// <summary>
    /// Historial completo de cualquier turno, abierto o cerrado. Lo usa el PDF.
    /// </summary>
    public async Task<ShiftDetailView?> GetShiftDetailAsync(
        int shiftId,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);

        var shift = await db.Shifts
            .AsNoTracking()
            .Include(x => x.Sales)
            .Include(x => x.Movements)
            .FirstOrDefaultAsync(x => x.Id == shiftId, cancellationToken);
        if (shift is null)
        {
            return null;
        }

        var products = await db.Products
            .AsNoTracking()
            .ToListAsync(cancellationToken);

        return await BuildShiftDetailAsync(db, shift, products, cancellationToken);
    }

    private static async Task<ShiftDetailView> BuildShiftDetailAsync(
        CafeDbContext db,
        Shift shift,
        IReadOnlyCollection<Product> products,
        CancellationToken cancellationToken)
    {
        var shiftSessions = await db.Sessions
            .AsNoTracking()
            .Include(x => x.Resource)
            .Include(x => x.Employee)
            .Where(x => x.ShiftId == shift.Id)
            .OrderByDescending(x => x.StartedAt)
            .ToListAsync(cancellationToken);

        var sessionById = shiftSessions.ToDictionary(x => x.Id);
        var liveSales = shift.Sales.Where(x => !x.IsVoided).ToList();

        decimal SalesFor(ResourceType type) => liveSales
            .Where(x => x.Kind == SaleKind.Session
                        && x.SessionId is int sessionId
                        && sessionById.TryGetValue(sessionId, out var session)
                        && session.Resource?.Type == type)
            .Sum(x => x.Total);

        static string Pay(PaymentMethod method) => method switch
        {
            PaymentMethod.Cash => "efectivo",
            PaymentMethod.Qr => "QR",
            PaymentMethod.Card => "tarjeta",
            _ => "otro",
        };

        var activities = liveSales
            .Select(sale =>
            {
                var session = sale.SessionId is int id && sessionById.TryGetValue(id, out var s)
                    ? s
                    : null;
                var title = session?.Resource?.Name
                    ?? ((sale.Kind is SaleKind.Manual or SaleKind.Product)
                        && !string.IsNullOrWhiteSpace(sale.Description)
                        ? sale.Description
                        : sale.Kind switch
                        {
                            SaleKind.Product => "Venta de producto",
                            SaleKind.Manual => "Venta manual",
                            _ => "Venta",
                        });
                var detail = session is not null
                    ? $"Sesión · {Pay(sale.PaymentMethod)}"
                    : $"{(sale.Kind switch
                        {
                            SaleKind.Product => "Producto",
                            SaleKind.Manual => "Otro servicio",
                            _ => "Venta",
                        })} · {Pay(sale.PaymentMethod)}";
                var kind = sale.Kind switch
                {
                    SaleKind.Manual => "Otro servicio",
                    SaleKind.Product => "Producto",
                    _ => "Venta",
                };

                return new ShiftActivityView(
                    sale.CreatedAt,
                    title,
                    detail,
                    sale.Total,
                    kind,
                    session?.Resource?.Type,
                    sale.SessionId);
            })
            .Concat(shift.Movements.Select(m => new ShiftActivityView(
                m.CreatedAt,
                m.Type switch
                {
                    CashMovementType.Income => "Ingreso de efectivo",
                    CashMovementType.Expense => "Gasto",
                    CashMovementType.Withdrawal => "Retiro",
                    _ => "Ajuste",
                },
                m.Description ?? string.Empty,
                m.Type is CashMovementType.Expense or CashMovementType.Withdrawal
                    ? -m.Amount
                    : m.Amount,
                "Movimiento")))
            .OrderByDescending(x => x.At)
            .Take(200)
            .ToList();

        var sessionViews = shiftSessions
            .Select(s => new ShiftSessionView(
                s.Id,
                s.Resource?.Name ?? $"Recurso {s.ResourceId}",
                s.Resource?.Type ?? ResourceType.Pc,
                s.StartedAt,
                s.EndedAt,
                s.Status,
                liveSales.Where(x => x.SessionId == s.Id).Sum(x => x.Total),
                s.Employee?.DisplayName ?? string.Empty,
                s.ControllerCount))
            .ToList();

        var initialCounts = new List<ProductCountView>();
        if (!string.IsNullOrWhiteSpace(shift.InitialProductCounts))
        {
            try
            {
                var lines = JsonSerializer.Deserialize<List<ProductCountLine>>(
                                shift.InitialProductCounts)
                            ?? [];
                var names = products.ToDictionary(x => x.Id, x => x.Name);
                initialCounts = lines
                    .Where(x => x.Quantity > 0)
                    .Select(x => new ProductCountView(
                        x.ProductId,
                        names.GetValueOrDefault(x.ProductId, $"Producto {x.ProductId}"),
                        x.Quantity))
                    .OrderBy(x => x.ProductName)
                    .ToList();
            }
            catch (JsonException)
            {
                // Datos de una versión anterior: no rompemos el historial del turno.
            }
        }

        return new ShiftDetailView(
            SalesFor(ResourceType.Pc),
            SalesFor(ResourceType.Billar),
            SalesFor(ResourceType.Ps5),
            sessionViews,
            activities,
            initialCounts);
    }

    // ---------------------------------------------------------------------
    // Agentes (SignalR)
    // ---------------------------------------------------------------------

    public async Task<bool> VerifyAgentKeyAsync(
        string key,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        var keys = await db.Settings
            .Where(x => x.Key == SettingKeys.AgentKey || x.Key == SettingKeys.LegacyAgentKey)
            .Select(x => x.Value)
            .ToListAsync(cancellationToken);

        return keys.Any(expected => SecureEquals(key, expected));
    }

    /// <summary>
    /// Registra un fotograma recibido por HTTP. Solo escribe auditoría cuando
    /// aparece un proceso a revisar, y solo una vez por cambio de proceso.
    /// </summary>
    public async Task RecordScreenFrameAsync(
        AgentScreenFrameUpload frame,
        int resourceId,
        CancellationToken cancellationToken = default)
    {
        var suspicious = AgentDefaults.IsSuspicious(frame.ForegroundProcess);
        var audit = _screens.IsSuspiciousChange(resourceId, frame.ForegroundProcess);
        _screens.Update(resourceId, new ScreenFrameView(
            frame.Png,
            frame.CapturedAtUtc,
            frame.ForegroundProcess,
            frame.WindowTitle,
            suspicious));

        if (!audit)
        {
            return;
        }

        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        var connection = _agents.Get(resourceId);
        AddAudit(
            db,
            null,
            "actividad-a-revisar",
            $"{connection?.ResourceCode ?? resourceId.ToString()}: {frame.ForegroundProcess} · {frame.WindowTitle}",
            resourceId,
            connection?.SessionId);
        await db.SaveChangesAsync(cancellationToken);
        NotifyChanged();
    }

    /// <summary>El encargado marca manualmente una actividad vista en la pantalla.</summary>
    public async Task<OperationResult> ReportActivityAsync(
        int resourceId,
        int employeeId,
        string detail,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);

        var employee = await db.Employees
            .FirstOrDefaultAsync(x => x.Id == employeeId && x.IsActive, cancellationToken);
        if (employee is null)
        {
            return OperationResult.Fail("No hay una persona de turno válida.");
        }

        var connection = _agents.Get(resourceId);
        AddAudit(
            db,
            employee.Id,
            "actividad-a-revisar",
            $"{connection?.ResourceCode ?? resourceId.ToString()}: {detail}",
            resourceId,
            connection?.SessionId);
        await db.SaveChangesAsync(cancellationToken);
        NotifyChanged();

        return OperationResult.Ok("Actividad registrada en el historial del turno.");
    }

    public async Task<AgentRegistrationResult> RegisterAgentAsync(
        AgentRegistration registration,
        string connectionId,
        string? remoteIp,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);

        var expectedKeys = await db.Settings
            .Where(x => x.Key == SettingKeys.AgentKey || x.Key == SettingKeys.LegacyAgentKey)
            .Select(x => x.Value)
            .ToListAsync(cancellationToken);

        if (!expectedKeys.Any(key => SecureEquals(registration.AgentKey, key)))
        {
            _logger.LogWarning("Intento de registro con clave inválida: {Code}", registration.ResourceCode);
            return AgentRegistrationResult.Fail("Clave de agente incorrecta. Cópiala desde Ajustes > Red.");
        }

        var resource = await db.Resources
            .Include(x => x.RatePlan)
            .FirstOrDefaultAsync(
                x => x.Code == registration.ResourceCode && x.IsActive,
                cancellationToken);

        if (resource is null)
        {
            return AgentRegistrationResult.Fail(
                $"El código {registration.ResourceCode} no existe en la central. Créalo en Ajustes > Recursos.");
        }

        if (resource.Type != ResourceType.Pc)
        {
            return AgentRegistrationResult.Fail("Solo las PCs usan el programa agente.");
        }

        var now = Now;
        _agents.Register(new AgentConnection(
            resource.Id,
            resource.Code,
            connectionId,
            registration.MachineName,
            string.IsNullOrWhiteSpace(registration.IpAddress) ? remoteIp : registration.IpAddress,
            registration.AgentVersion,
            now,
            now,
            AgentRuntimeState.Locked,
            null,
            null));

        resource.LastSeenAt = now;
        resource.AgentVersion = registration.AgentVersion;
        if (string.IsNullOrWhiteSpace(resource.IpAddress) && !string.IsNullOrWhiteSpace(remoteIp))
        {
            resource.IpAddress = remoteIp;
        }

        var session = await db.Sessions
            .AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.ResourceId == resource.Id && x.Status == SessionStatus.Active,
                cancellationToken);

        var maintenance = _maintenance.TryGetValue(resource.Id, out var until) && until > now;

        AgentRuntimeState state;
        AgentCommand command;
        if (session is not null)
        {
            state = AgentRuntimeState.InSession;
            command = new AgentCommand(
                AgentCommandType.StartSession,
                Message: "Sesión en curso.",
                SessionId: session.Id,
                EndsAtUtc: session.PlannedEndAt,
                PlannedMinutes: session.PlannedMinutes,
                PrepaidAmount: session.PrepaidAmount,
                ResourceName: resource.Name,
                StartedAtUtc: session.StartedAt,
                PricePerHour: session.PricePerHour,
                MinimumMinutes: session.MinimumMinutes,
                BillingIncrementMinutes: session.BillingIncrementMinutes,
                GraceMinutes: session.GraceMinutes);
        }
        else if (maintenance)
        {
            state = AgentRuntimeState.Maintenance;
            command = new AgentCommand(
                AgentCommandType.MaintenanceUnlock,
                "Modo mantenimiento activo.",
                MaintenanceMinutes: AgentDefaults.MaintenanceMinutes);
        }
        else
        {
            state = AgentRuntimeState.Locked;
            command = new AgentCommand(
                AgentCommandType.Lock,
                "Equipo bloqueado. Pide al encargado que habilite tu tiempo.");
        }

        await _hub.Clients.Client(connectionId)
            .SendAsync(AgentHubMethods.ReceiveCommand, command, cancellationToken);

        AddAudit(db, null, "agente-conectado",
            $"{resource.Code} · {registration.MachineName} · {registration.AgentVersion}",
            resource.Id);
        await db.SaveChangesAsync(cancellationToken);
        NotifyChanged();

        return new AgentRegistrationResult(
            true,
            "Agente registrado.",
            resource.Id,
            resource.Name,
            resource.Type.ToString(),
            state);
    }

    public async Task HandleAgentDisconnectedAsync(string connectionId)
    {
        var connection = _agents.Unregister(connectionId);
        if (connection is null)
        {
            return;
        }

        await using var db = await _dbFactory.CreateDbContextAsync();
        AddAudit(db, null, "agente-desconectado", connection.ResourceCode, connection.ResourceId);
        await db.SaveChangesAsync();
        _logger.LogInformation("Agente desconectado: {Code}", connection.ResourceCode);
        NotifyChanged();
    }

    public void UpdateAgentHeartbeat(
        string connectionId,
        AgentRuntimeState state,
        int? sessionId,
        int? remainingSeconds)
    {
        _agents.UpdateHeartbeat(connectionId, state, sessionId, remainingSeconds);
    }

    public async Task<MaintenanceUnlockResponse> RequestMaintenanceUnlockAsync(
        MaintenanceUnlockRequest request,
        string connectionId,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);

        var resource = await db.Resources
            .FirstOrDefaultAsync(
                x => x.Code == request.ResourceCode && x.IsActive && x.Type == ResourceType.Pc,
                cancellationToken);
        if (resource is null)
        {
            return new MaintenanceUnlockResponse(false, "Equipo no registrado.");
        }

        var ownerHash = await db.Settings
            .Where(x => x.Key == SettingKeys.OwnerPasswordHash)
            .Select(x => x.Value)
            .FirstOrDefaultAsync(cancellationToken);

        if (!PasswordHasher.Verify(request.Password, ownerHash))
        {
            return new MaintenanceUnlockResponse(false, "Contraseña de dueño incorrecta.");
        }

        var hasSession = await db.Sessions.AnyAsync(
            x => x.ResourceId == resource.Id && x.Status == SessionStatus.Active,
            cancellationToken);
        if (hasSession)
        {
            return new MaintenanceUnlockResponse(false, "Hay una sesión activa en este equipo.");
        }

        _maintenance[resource.Id] = Now.AddMinutes(AgentDefaults.MaintenanceMinutes);

        await _hub.Clients.Client(connectionId)
            .SendAsync(
                AgentHubMethods.ReceiveCommand,
                new AgentCommand(
                    AgentCommandType.MaintenanceUnlock,
                    "Modo mantenimiento autorizado.",
                    MaintenanceMinutes: AgentDefaults.MaintenanceMinutes),
                cancellationToken);

        AddAudit(db, null, "mantenimiento-por-password",
            $"{resource.Code}: desbloqueo con contraseña de dueño.", resource.Id);
        await db.SaveChangesAsync(cancellationToken);
        NotifyChanged();

        return new MaintenanceUnlockResponse(
            true,
            $"Equipo desbloqueado por {AgentDefaults.MaintenanceMinutes} minutos. Al reiniciar vuelve a quedar bloqueado.",
            AgentDefaults.MaintenanceMinutes);
    }

    public async Task<OperationResult> RequestMaintenanceLockAsync(
        MaintenanceLockRequest request,
        string connectionId,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);

        var resource = await db.Resources
            .FirstOrDefaultAsync(
                x => x.Code == request.ResourceCode && x.IsActive && x.Type == ResourceType.Pc,
                cancellationToken);
        if (resource is null)
        {
            return OperationResult.Fail("Equipo no registrado.");
        }

        var ownerHash = await db.Settings
            .Where(x => x.Key == SettingKeys.OwnerPasswordHash)
            .Select(x => x.Value)
            .FirstOrDefaultAsync(cancellationToken);

        if (!PasswordHasher.Verify(request.Password, ownerHash))
        {
            return OperationResult.Fail("Contraseña de dueño incorrecta.");
        }

        _maintenance.TryRemove(resource.Id, out _);

        await _hub.Clients.Client(connectionId)
            .SendAsync(
                AgentHubMethods.ReceiveCommand,
                new AgentCommand(AgentCommandType.Lock, "Mantenimiento finalizado desde el agente."),
                cancellationToken);

        AddAudit(db, null, "mantenimiento-bloqueado-agente",
            $"{resource.Code}: mantenimiento finalizado desde el agente.", resource.Id);
        await db.SaveChangesAsync(cancellationToken);
        NotifyChanged();

        return OperationResult.Ok($"{resource.Name} bloqueada de nuevo.");
    }

    /// <summary>
    /// Permite al agente comprobar la clave del dueño sin desbloquear la PC.
    /// Se usa para abrir la configuración del agente sin efectos secundarios.
    /// </summary>
    public async Task<OperationResult> VerifyOwnerPasswordAsync(
        string password,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);

        var ownerHash = await db.Settings
            .Where(x => x.Key == SettingKeys.OwnerPasswordHash)
            .Select(x => x.Value)
            .FirstOrDefaultAsync(cancellationToken);

        return PasswordHasher.Verify(password, ownerHash)
            ? OperationResult.Ok("Clave de dueño verificada.")
            : OperationResult.Fail("Contraseña de dueño incorrecta.");
    }

    public async Task ReportAgentEventAsync(
        AgentSessionEvent agentEvent,
        string connectionId,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);

        AddAudit(db, null, $"agente-{agentEvent.EventType}", agentEvent.Detail ?? string.Empty,
            null, agentEvent.SessionId);

        if (agentEvent.EventType == "prepaid-ended" && agentEvent.SessionId is not null)
        {
            var session = await db.Sessions
                .Include(x => x.Resource)
                .FirstOrDefaultAsync(x => x.Id == agentEvent.SessionId, cancellationToken);

            if (session is not null && session.Status == SessionStatus.Active)
            {
                session.Status = SessionStatus.Finished;
                session.EndedAt = session.PlannedEndAt ?? Now;
                session.EndReason = "Tiempo prepago agotado (agente)";
                AddAudit(db, session.EmployeeId, "sesion-auto-finalizada",
                    session.Resource?.Name ?? string.Empty, session.ResourceId, session.Id);
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        NotifyChanged();
    }

    // ---------------------------------------------------------------------
    // Expiración automática
    // ---------------------------------------------------------------------

    public async Task AutoExpireAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        var changed = false;
        List<SessionExpiredNotice>? expiredNotices = null;
        try
        {
            await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
            var now = Now;

            var expired = await db.Sessions
                .Include(x => x.Resource)
                .Where(x => x.Status == SessionStatus.Active &&
                            x.Mode == SessionMode.Prepaid &&
                            x.PlannedEndAt != null &&
                            x.PlannedEndAt <= now)
                .ToListAsync(cancellationToken);

            foreach (var session in expired)
            {
                session.Status = SessionStatus.Finished;
                session.EndedAt = session.PlannedEndAt ?? now;
                session.EndReason = "Tiempo prepago agotado";
                AddAudit(db, session.EmployeeId, "sesion-auto-finalizada",
                    $"{session.Resource?.Name}: tiempo prepago agotado.", session.ResourceId, session.Id);

                if (session.Resource is not null)
                {
                    (expiredNotices ??= []).Add(new SessionExpiredNotice(
                        session.Id,
                        session.ResourceId,
                        session.Resource.Name,
                        session.Resource.Type,
                        session.EndedAt ?? now));
                }

                if (session.Resource?.HasAgent == true)
                {
                    await SendToResourceAsync(
                        session.ResourceId,
                        new AgentCommand(AgentCommandType.Lock, "Tiempo agotado. Pide una extensión."),
                        cancellationToken);
                }
            }

            var maintenanceExpired = false;
            foreach (var entry in _maintenance.Where(x => x.Value <= now).ToList())
            {
                if (_maintenance.TryRemove(entry.Key, out _))
                {
                    maintenanceExpired = true;
                    await SendToResourceAsync(
                        entry.Key,
                        new AgentCommand(AgentCommandType.Lock, "Terminó el tiempo de mantenimiento."),
                        cancellationToken);

                    AddAudit(db, null, "mantenimiento-expirado", string.Empty, entry.Key);
                }
            }

            if (expired.Count > 0 || maintenanceExpired)
            {
                await db.SaveChangesAsync(cancellationToken);
                changed = true;
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al expirar sesiones");
        }
        finally
        {
            _gate.Release();
            if (changed)
            {
                NotifyChanged();
            }

            if (expiredNotices is not null)
            {
                foreach (var notice in expiredNotices)
                {
                    try
                    {
                        SessionTimeExpired?.Invoke(notice);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogWarning(ex, "Error en suscriptor de SessionTimeExpired");
                    }
                }
            }
        }
    }

    // ---------------------------------------------------------------------
    // Helpers
    // ---------------------------------------------------------------------

    private async Task<(int EmployeeId, int ShiftId)?> ResolveCollectorAsync(
        CafeDbContext db,
        CafeSession session,
        Employee current,
        CancellationToken cancellationToken)
    {
        if (session.EmployeeId == current.Id)
        {
            var ownShift = await db.Shifts.FirstOrDefaultAsync(
                x => x.Id == session.ShiftId && x.Status == ShiftStatus.Open,
                cancellationToken);

            return ownShift is null ? null : (current.Id, ownShift.Id);
        }

        if (current.Role != EmployeeRole.Owner)
        {
            return null;
        }

        var ownerShift = await db.Shifts.FirstOrDefaultAsync(
            x => x.EmployeeId == current.Id && x.Status == ShiftStatus.Open,
            cancellationToken);

        return ownerShift is null ? null : (current.Id, ownerShift.Id);
    }

    private async Task<Employee?> RequireOwnerAsync(
        CafeDbContext db,
        int employeeId,
        CancellationToken cancellationToken)
    {
        var employee = await db.Employees
            .FirstOrDefaultAsync(x => x.Id == employeeId && x.IsActive, cancellationToken);

        return employee?.Role == EmployeeRole.Owner ? employee : null;
    }

    private async Task<bool> SendToResourceAsync(
        int resourceId,
        AgentCommand command,
        CancellationToken cancellationToken = default)
    {
        var connection = _agents.Get(resourceId);
        if (connection is null)
        {
            return false;
        }

        try
        {
            await _hub.Clients.Client(connection.ConnectionId)
                .SendAsync(AgentHubMethods.ReceiveCommand, command, cancellationToken);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "No se pudo enviar el comando {Command} a {Resource}", command.Type, resourceId);
            return false;
        }
    }

    private static ShiftSummary BuildSummary(Shift shift)
        => ShiftSummaryCalculator.Build(shift, shift.Sales, shift.Movements);

    private static EmployeeView ToEmployeeView(Employee employee)
        => new(employee.Id, employee.DisplayName, employee.Role, employee.IsActive, employee.PhotoSource);

    private static ShiftSummaryView ToView(ShiftSummary summary)
        => new(
            summary.ShiftId,
            summary.EmployeeId,
            summary.EmployeeName,
            summary.OpenedAt,
            summary.ClosedAt,
            summary.Status,
            summary.OpeningCash,
            summary.ExpectedCash,
            summary.CountedCash,
            summary.Difference,
            summary.TotalSales,
            summary.CashSales,
            summary.QrSales,
            summary.CardSales,
            summary.OtherSales,
            summary.SessionSales,
            summary.ProductSales,
            summary.ManualSales,
            summary.SaleCount,
            summary.SessionCount);

    private static void AddAudit(
        CafeDbContext db,
        int? employeeId,
        string action,
        string details,
        int? resourceId = null,
        int? sessionId = null)
    {
        db.AuditEntries.Add(new AuditEntry
        {
            At = DateTimeOffset.UtcNow,
            EmployeeId = employeeId,
            ResourceId = resourceId,
            SessionId = sessionId,
            Action = action,
            Details = details,
        });
    }

    private static bool SecureEquals(string? a, string? b)
    {
        var hashA = SHA256.HashData(Encoding.UTF8.GetBytes(a ?? string.Empty));
        var hashB = SHA256.HashData(Encoding.UTF8.GetBytes(b ?? string.Empty));
        return CryptographicOperations.FixedTimeEquals(hashA, hashB);
    }

    private static string Money(decimal value)
        => value.ToString("0.00", Culture);

    private void NotifyChanged()
    {
        try
        {
            Changed?.Invoke();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Error en suscriptor de Changed");
        }
    }
}

using CyberCafe.Domain;

namespace CyberCafe.Contracts;

public enum ResourceLiveStatus
{
    Offline = 0,
    Locked = 1,
    Available = 2,
    InUse = 3,
    Maintenance = 4,
}

public sealed record EmployeeView(
    int Id,
    string DisplayName,
    EmployeeRole Role,
    bool IsActive,
    string? PhotoSource = null);

/// <summary>Datos editables del perfil de un empleado.</summary>
public sealed record EmployeeProfileUpdateRequest(
    int EmployeeId,
    string DisplayName,
    string? PhotoSource);

public sealed record RatePlanView(
    int Id,
    string Name,
    ResourceType ResourceType,
    decimal PricePerHour,
    int MinimumMinutes,
    int BillingIncrementMinutes,
    int GraceMinutes,
    int AssignedResources);

/// <summary>Una unidad vendida en el turno: corresponde a una casilla «Vendí».</summary>
public sealed record ProductSaleView(
    int SaleId,
    decimal Amount,
    DateTimeOffset CreatedAt);

public sealed record ProductView(
    int Id,
    string Name,
    ProductCategory Category,
    decimal Price,
    int? Stock,
    bool IsActive,
    string? ImageSource = null,
    int SoldInShift = 0,
    IReadOnlyList<ProductSaleView>? SalesInShift = null);

/// <summary>Anulación de unidades vendidas con el motivo que pidió el dueño.</summary>
public sealed record ProductVoidRequest(
    int ProductId,
    int Quantity,
    string Reason,
    int? SaleId = null);

public sealed record ResourceView(
    int Id,
    string Code,
    string Name,
    ResourceType Type,
    ResourceSection Section,
    string? IpAddress,
    bool IsActive,
    bool AgentOnline,
    ResourceLiveStatus Status,
    int? SessionId,
    SessionMode? Mode,
    DateTimeOffset? StartedAt,
    DateTimeOffset? PlannedEndAt,
    int? PlannedMinutes,
    decimal PrepaidAmount,
    int ElapsedMinutes,
    int BillableMinutes,
    decimal AccruedAmount,
    decimal ExtraDue,
    string? EmployeeName,
    int RatePlanId,
    string? RatePlanName,
    decimal PricePerHour,
    int MinimumMinutes,
    int BillingIncrementMinutes,
    DateTimeOffset? LastSeenAt,
    string? Notes,
    int ControllerCount = 1);

public sealed record ShiftSummaryView(
    int ShiftId,
    int EmployeeId,
    string EmployeeName,
    DateTimeOffset OpenedAt,
    DateTimeOffset? ClosedAt,
    ShiftStatus Status,
    decimal OpeningCash,
    decimal ExpectedCash,
    decimal? CountedCash,
    decimal? Difference,
    decimal TotalSales,
    decimal CashSales,
    decimal QrSales,
    decimal CardSales,
    decimal OtherSales,
    decimal SessionSales,
    decimal ProductSales,
    decimal ManualSales,
    int SaleCount,
    int SessionCount);

/// <summary>Una sesión del turno con entrada, salida y lo que dejó cobrado.</summary>
public sealed record ShiftSessionView(
    int SessionId,
    string ResourceName,
    ResourceType Type,
    DateTimeOffset StartedAt,
    DateTimeOffset? EndedAt,
    SessionStatus Status,
    decimal Amount,
    string EmployeeName,
    int ControllerCount = 1);

/// <summary>Una venta o movimiento de efectivo ocurrido durante el turno.</summary>
public sealed record ShiftActivityView(
    DateTimeOffset At,
    string Title,
    string Detail,
    decimal Amount,
    string Kind,
    ResourceType? ResourceType = null,
    int? SessionId = null);

/// <summary>Producto contado al abrir el turno (solo personal).</summary>
public sealed record ProductCountLine(int ProductId, int Quantity);

/// <summary>Conteo inicial ya guardado, con el nombre del producto para mostrarlo.</summary>
public sealed record ProductCountView(
    int ProductId,
    string ProductName,
    int Quantity);

/// <summary>Detalle del turno abierto: desglose por tipo y todo lo que pasó en él.</summary>
public sealed record ShiftDetailView(
    decimal SessionSalesPc,
    decimal SessionSalesBillar,
    decimal SessionSalesConsolas,
    IReadOnlyList<ShiftSessionView> Sessions,
    IReadOnlyList<ShiftActivityView> Activities,
    IReadOnlyList<ProductCountView> InitialProductCounts);

public sealed record CentralSnapshot(
    DateTimeOffset Now,
    bool IsOwner,
    EmployeeView? CurrentEmployee,
    ShiftSummaryView? CurrentShift,
    IReadOnlyList<ResourceView> Resources,
    IReadOnlyList<EmployeeView> Employees,
    IReadOnlyList<RatePlanView> Rates,
    IReadOnlyList<ProductView> Products,
    IReadOnlyList<ShiftSummaryView> RecentShifts,
    int OnlineAgents,
    int ClientAgentsConfigured,
    NetworkInfo Network,
    string? QrPaymentImage = null,
    string? AlarmSound = null,
    string? LogoImage = null,
    ShiftDetailView? CurrentShiftDetail = null);

/// <summary>
/// Aviso que emite la central cuando un prepago se queda sin tiempo.
/// La interfaz solo muestra la alarma para recursos sin agente propio (billares y consolas).
/// </summary>
public sealed record SessionExpiredNotice(
    int SessionId,
    int ResourceId,
    string ResourceName,
    ResourceType ResourceType,
    DateTimeOffset EndedAt);

public sealed record NetworkInfo(
    string ServerName,
    IReadOnlyList<string> LocalAddresses,
    int Port,
    string AgentKey,
    string DatabasePath,
    int ConnectedAgents);

public sealed record LoginResult(
    bool Success,
    string Message,
    EmployeeView? Employee = null,
    bool MustOpenShift = false,
    ShiftSummaryView? ActiveShift = null);

public sealed record OperationResult(
    bool Success,
    string Message,
    int? Id = null)
{
    public static OperationResult Ok(string message = "Listo", int? id = null) => new(true, message, id);
    public static OperationResult Fail(string message) => new(false, message);
}

public sealed record StartSessionRequest(
    int ResourceId,
    SessionMode Mode,
    int? PlannedMinutes,
    PaymentMethod PaymentMethod,
    string? Notes = null,
    int ControllerCount = 1);

public sealed record StopSessionRequest(
    int SessionId,
    PaymentMethod PaymentMethod,
    bool WaiveExtra = false);

public sealed record ExtendSessionRequest(
    int SessionId,
    int AdditionalMinutes,
    PaymentMethod PaymentMethod);

/// <summary>Traslada una sesión activa a otra máquina del mismo tipo.</summary>
public sealed record MoveSessionRequest(
    int SessionId,
    int TargetResourceId,
    int EmployeeId);

public sealed record OpenShiftRequest(
    int EmployeeId,
    decimal OpeningCash,
    IReadOnlyList<ProductCountLine>? InitialProductCounts = null);

public sealed record CloseShiftRequest(int ShiftId, decimal CountedCash, string? Notes = null);

public sealed record ProductSaleLine(int ProductId, int Quantity);

public sealed record ProductSaleRequest(
    IReadOnlyList<ProductSaleLine> Lines,
    PaymentMethod PaymentMethod);

/// <summary>Cobro de un servicio suelto (impresión, fotocopias, etc.).</summary>
public sealed record OtherServiceSaleRequest(
    string Description,
    decimal Amount,
    PaymentMethod PaymentMethod);

public sealed record RatePlanUpdateRequest(
    int Id,
    string Name,
    decimal PricePerHour,
    int MinimumMinutes,
    int BillingIncrementMinutes,
    int GraceMinutes);

public sealed record ResourceUpsertRequest(
    int? Id,
    string Code,
    string Name,
    ResourceType Type,
    ResourceSection Section,
    string? IpAddress,
    int RatePlanId,
    bool IsActive,
    string? Notes);

/// <summary>
/// Alta rápida desde Ajustes → Equipos: el código se genera solo y, si no se elige
/// una tarifa existente, se crea una con el nombre del equipo.
/// </summary>
public sealed record QuickResourceRequest(
    string Name,
    ResourceType Type,
    int? RatePlanId = null,
    decimal? PricePerHour = null);

public sealed record ProductUpsertRequest(
    int? Id,
    string Name,
    ProductCategory Category,
    decimal Price,
    int? Stock,
    bool IsActive,
    string? ImageSource = null);

public sealed record ChangePasswordRequest(
    bool OwnerPassword,
    string CurrentPassword,
    string NewPassword);

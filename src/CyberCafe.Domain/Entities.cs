using CyberCafe.Domain.Billing;

namespace CyberCafe.Domain;

public class Employee
{
    public int Id { get; set; }
    public string DisplayName { get; set; } = string.Empty;
    public EmployeeRole Role { get; set; } = EmployeeRole.Staff;
    public bool IsActive { get; set; } = true;
    public int SortOrder { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>Foto o logo del perfil, guardada como ruta administrada.</summary>
    public string? PhotoSource { get; set; }

    public List<Shift> Shifts { get; set; } = [];
}

public class RatePlan
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public ResourceType ResourceType { get; set; } = ResourceType.Pc;

    /// <summary>Precio por hora en bolivianos.</summary>
    public decimal PricePerHour { get; set; } = 4m;

    /// <summary>Tiempo mínimo que se cobra, en minutos. Ej.: 30.</summary>
    public int MinimumMinutes { get; set; } = 30;

    /// <summary>Cada cuántos minutos se redondea el cobro. Ej.: 30.</summary>
    public int BillingIncrementMinutes { get; set; } = 30;

    /// <summary>Minutos de cortesía para sesiones libres (0 = sin cortesía).</summary>
    public int GraceMinutes { get; set; }

    public bool IsActive { get; set; } = true;

    public BillingSnapshot ToSnapshot() => new(
        PricePerHour,
        MinimumMinutes,
        BillingIncrementMinutes,
        GraceMinutes);
}

public class Resource
{
    public int Id { get; set; }

    /// <summary>Código único que usa el agente para identificarse. Ej.: PC-01.</summary>
    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;
    public ResourceType Type { get; set; } = ResourceType.Pc;
    public ResourceSection Section { get; set; } = ResourceSection.General;

    /// <summary>IP fija o reservada por DHCP del equipo cliente (solo PCs).</summary>
    public string? IpAddress { get; set; }

    public string? MacAddress { get; set; }

    public int RatePlanId { get; set; }
    public RatePlan? RatePlan { get; set; }

    public bool IsActive { get; set; } = true;
    public int SortOrder { get; set; }
    public DateTimeOffset? LastSeenAt { get; set; }
    public string? AgentVersion { get; set; }
    public string? Notes { get; set; }

    public List<CafeSession> Sessions { get; set; } = [];

    public bool HasAgent => Type == ResourceType.Pc;
}

public class CafeSession
{
    public int Id { get; set; }

    public int ResourceId { get; set; }
    public Resource? Resource { get; set; }

    public int EmployeeId { get; set; }
    public Employee? Employee { get; set; }

    public int ShiftId { get; set; }
    public Shift? Shift { get; set; }

    public SessionMode Mode { get; set; } = SessionMode.Open;
    public SessionStatus Status { get; set; } = SessionStatus.Active;

    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset? EndedAt { get; set; }

    /// <summary>Minutos comprados en modalidad prepago.</summary>
    public int? PlannedMinutes { get; set; }

    /// <summary>Hora en la que se debe bloquear automáticamente (prepago).</summary>
    public DateTimeOffset? PlannedEndAt { get; set; }

    public decimal PrepaidAmount { get; set; }

    /// <summary>Cantidad de mandos usados (solo consolas PS5). 1 por defecto.</summary>
    public int ControllerCount { get; set; } = 1;

    // Copia de la tarifa al iniciar: si el dueño cambia precios, el historial no cambia.
    public int RatePlanId { get; set; }
    public string RatePlanName { get; set; } = string.Empty;
    public decimal PricePerHour { get; set; }
    public int MinimumMinutes { get; set; }
    public int BillingIncrementMinutes { get; set; }
    public int GraceMinutes { get; set; }

    public string? EndReason { get; set; }
    public string? Notes { get; set; }
    public DateTimeOffset? LastHeartbeatAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public List<Sale> Sales { get; set; } = [];

    public bool IsActive => Status == SessionStatus.Active;

    public BillingSnapshot Billing => new(
        PricePerHour,
        MinimumMinutes,
        BillingIncrementMinutes,
        GraceMinutes);
}

public class Shift
{
    public int Id { get; set; }

    public int EmployeeId { get; set; }
    public Employee? Employee { get; set; }

    public DateTimeOffset OpenedAt { get; set; }
    public DateTimeOffset? ClosedAt { get; set; }

    public decimal OpeningCash { get; set; }
    public decimal? CountedCash { get; set; }
    public decimal? ExpectedCash { get; set; }
    public decimal? Difference { get; set; }

    public ShiftStatus Status { get; set; } = ShiftStatus.Open;
    public string? Notes { get; set; }

    /// <summary>
    /// Cantidades de productos que el personal anotó al abrir el turno.
    /// Se guarda como JSON para no crear tablas nuevas: [{"ProductId":1,"Quantity":10}].
    /// El dueño no registra este conteo.
    /// </summary>
    public string? InitialProductCounts { get; set; }

    public List<Sale> Sales { get; set; } = [];
    public List<CashMovement> Movements { get; set; } = [];
}

public class Sale
{
    public int Id { get; set; }

    public int ShiftId { get; set; }
    public Shift? Shift { get; set; }

    public int EmployeeId { get; set; }
    public Employee? Employee { get; set; }

    public int? SessionId { get; set; }
    public CafeSession? Session { get; set; }

    public int? ProductId { get; set; }
    public Product? Product { get; set; }

    public SaleKind Kind { get; set; } = SaleKind.Manual;
    public string Description { get; set; } = string.Empty;
    public int Quantity { get; set; } = 1;
    public decimal UnitPrice { get; set; }
    public decimal Total { get; set; }
    public PaymentMethod PaymentMethod { get; set; } = PaymentMethod.Cash;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public bool IsVoided { get; set; }
    public string? VoidReason { get; set; }
    public DateTimeOffset? VoidedAt { get; set; }
}

public class Product
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public ProductCategory Category { get; set; } = ProductCategory.Soda;
    public decimal Price { get; set; }
    public decimal? Cost { get; set; }

    /// <summary>Stock actual. null = no se controla inventario.</summary>
    public int? Stock { get; set; }

    /// <summary>
    /// Cantidad base definida por el dueño. Al cerrar un turno, el stock actual
    /// vuelve a este valor para que el siguiente turno empiece con la cantidad
    /// predeterminada del dueño.
    /// </summary>
    public int? BaseStock { get; set; }

    public bool IsActive { get; set; } = true;
    public int SortOrder { get; set; }

    /// <summary>
    /// Imagen del producto. Se guarda como ruta relativa dentro de la carpeta de datos
    /// (por ejemplo images/products/foto.png) para que funcione sin internet.
    /// </summary>
    public string? ImageSource { get; set; }
}

public class CashMovement
{
    public int Id { get; set; }

    public int ShiftId { get; set; }
    public Shift? Shift { get; set; }

    public int EmployeeId { get; set; }
    public Employee? Employee { get; set; }

    public CashMovementType Type { get; set; }
    public decimal Amount { get; set; }
    public string Description { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public class AppSetting
{
    public string Key { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
}

public class AuditEntry
{
    public int Id { get; set; }
    public DateTimeOffset At { get; set; } = DateTimeOffset.UtcNow;
    public int? EmployeeId { get; set; }
    public int? ResourceId { get; set; }
    public int? SessionId { get; set; }
    public string Action { get; set; } = string.Empty;
    public string Details { get; set; } = string.Empty;
}

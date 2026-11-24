namespace CyberCafe.Contracts;

public enum AgentRuntimeState
{
    Locked = 0,
    InSession = 1,
    Maintenance = 2,
}

public enum AgentCommandType
{
    Lock = 0,
    StartSession = 1,
    ExtendSession = 2,
    MaintenanceUnlock = 3,
    MaintenanceLock = 4,
    Shutdown = 5,
    Restart = 6,
    ShowMessage = 7,
    Suspend = 8,
}

public sealed record AgentRegistration(
    string ResourceCode,
    string AgentKey,
    string MachineName,
    string? IpAddress,
    string AgentVersion,
    string OsVersion);

public sealed record AgentRegistrationResult(
    bool Success,
    string Message,
    int? ResourceId = null,
    string? ResourceName = null,
    string? ResourceType = null,
    AgentRuntimeState State = AgentRuntimeState.Locked)
{
    public static AgentRegistrationResult Fail(string message) => new(false, message);
}

public sealed record AgentHeartbeat(
    string ResourceCode,
    AgentRuntimeState State,
    int? SessionId,
    int? RemainingSeconds,
    DateTimeOffset ReportedAtUtc,
    string? Detail = null);

public sealed record AgentCommand(
    AgentCommandType Type,
    string Message = "",
    int? SessionId = null,
    DateTimeOffset? EndsAtUtc = null,
    int? PlannedMinutes = null,
    decimal PrepaidAmount = 0m,
    string? ResourceName = null,
    int? MaintenanceMinutes = null,
    DateTimeOffset? StartedAtUtc = null,
    decimal PricePerHour = 0m,
    int MinimumMinutes = 0,
    int BillingIncrementMinutes = 0,
    int GraceMinutes = 0);

public sealed record MaintenanceUnlockRequest(string ResourceCode, string Password);

public sealed record OwnerPasswordCheck(string Password);

public sealed record MaintenanceUnlockResponse(bool Success, string Message, int? MaintenanceMinutes = null);

public sealed record AgentSessionEvent(
    string ResourceCode,
    int? SessionId,
    string EventType,
    DateTimeOffset AtUtc,
    string? Detail = null);

/// <summary>Rutas HTTP públicas que la central ofrece a los agentes de la LAN.</summary>
public static class AgentRoutes
{
    /// <summary>Logo del negocio configurado por el dueño.</summary>
    public const string Logo = "/branding/logo";
}

public static class AgentHubMethods
{
    public const string Route = "/hubs/agent";
    public const string Register = nameof(Register);
    public const string Heartbeat = nameof(Heartbeat);
    public const string ReportEvent = nameof(ReportEvent);
    public const string RequestMaintenanceUnlock = nameof(RequestMaintenanceUnlock);
    public const string VerifyOwnerPassword = nameof(VerifyOwnerPassword);
    public const string ReceiveCommand = nameof(ReceiveCommand);
}

public static class AgentDefaults
{
    public const int DefaultPort = 5080;
    public const int HeartbeatSeconds = 10;
    public const int MaintenanceMinutes = 30;
}

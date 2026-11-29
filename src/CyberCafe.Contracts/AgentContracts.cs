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
    StartMonitoring = 9,
    StopMonitoring = 10,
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

public sealed record MaintenanceLockRequest(string ResourceCode, string Password);

public sealed record OwnerPasswordCheck(string Password);

public sealed record MaintenanceUnlockResponse(bool Success, string Message, int? MaintenanceMinutes = null);

public sealed record AgentSessionEvent(
    string ResourceCode,
    int? SessionId,
    string EventType,
    DateTimeOffset AtUtc,
    string? Detail = null);

/// <summary>
/// Un fotograma de la pantalla del agente. Se envía por HTTP (no por SignalR)
/// porque la imagen es mucho más grande que una orden.
/// </summary>
public sealed record AgentScreenFrameUpload(
    string ResourceCode,
    string AgentKey,
    byte[] Png,
    DateTimeOffset CapturedAtUtc,
    string? ForegroundProcess,
    string? WindowTitle);

/// <summary>Rutas HTTP públicas que la central ofrece a los agentes de la LAN.</summary>
public static class AgentRoutes
{
    /// <summary>Logo del negocio configurado por el dueño.</summary>
    public const string Logo = "/branding/logo";

    /// <summary>Fotogramas del monitoreo de pantalla (solo agentes autenticados).</summary>
    public const string ScreenFrame = "/agent-screen/frame";
}

public static class AgentHubMethods
{
    public const string Route = "/hubs/agent";
    public const string Register = nameof(Register);
    public const string Heartbeat = nameof(Heartbeat);
    public const string ReportEvent = nameof(ReportEvent);
    public const string RequestMaintenanceUnlock = nameof(RequestMaintenanceUnlock);
    public const string RequestMaintenanceLock = nameof(RequestMaintenanceLock);
    public const string VerifyOwnerPassword = nameof(VerifyOwnerPassword);
    public const string ReceiveCommand = nameof(ReceiveCommand);
}

public static class AgentDefaults
{
    public const int DefaultPort = 5080;
    public const int HeartbeatSeconds = 10;
    public const int MaintenanceMinutes = 30;
    public const int ScreenFrameSeconds = 2;

    /// <summary>
    /// Procesos que se marcan como actividad a revisar. No bloquean la PC:
    /// solo generan un aviso en la central para que el encargado lo verifique.
    /// </summary>
    public static readonly IReadOnlySet<string> SuspiciousProcesses =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "taskmgr", "cmd", "powershell", "pwsh", "regedit",
            "gpedit", "mmc", "msconfig", "control",
        };

    public static bool IsSuspicious(string? process)
        => !string.IsNullOrWhiteSpace(process)
           && SuspiciousProcesses.Contains(process.Trim());
}

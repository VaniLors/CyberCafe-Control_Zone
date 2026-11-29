using CyberCafe.Contracts;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;

namespace CyberCafe.Server;

/// <summary>
/// Canal en tiempo real entre la central y el programa que corre en cada PC.
/// El agente se identifica con su código (PC-01) y la clave de agente.
/// </summary>
public sealed class AgentHub : Hub
{
    private readonly CentralService _central;
    private readonly ILogger<AgentHub> _logger;

    public AgentHub(CentralService central, ILogger<AgentHub> logger)
    {
        _central = central;
        _logger = logger;
    }

    public Task<AgentRegistrationResult> Register(AgentRegistration registration)
    {
        var remoteIp = Context.GetHttpContext()?.Connection.RemoteIpAddress?.ToString();
        _logger.LogInformation(
            "Registro de agente {Code} desde {Ip}",
            registration.ResourceCode,
            remoteIp);

        return _central.RegisterAgentAsync(registration, Context.ConnectionId, remoteIp);
    }

    public Task Heartbeat(AgentHeartbeat heartbeat)
    {
        _central.UpdateAgentHeartbeat(
            Context.ConnectionId,
            heartbeat.State,
            heartbeat.SessionId,
            heartbeat.RemainingSeconds);

        return Task.CompletedTask;
    }

    public Task ReportEvent(AgentSessionEvent agentEvent)
        => _central.ReportAgentEventAsync(agentEvent, Context.ConnectionId);

    public Task<MaintenanceUnlockResponse> RequestMaintenanceUnlock(MaintenanceUnlockRequest request)
        => _central.RequestMaintenanceUnlockAsync(request, Context.ConnectionId);

    public Task<OperationResult> RequestMaintenanceLock(MaintenanceLockRequest request)
        => _central.RequestMaintenanceLockAsync(request, Context.ConnectionId);

    public Task<OperationResult> VerifyOwnerPassword(OwnerPasswordCheck request)
        => _central.VerifyOwnerPasswordAsync(request.Password);

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        await _central.HandleAgentDisconnectedAsync(Context.ConnectionId);
        await base.OnDisconnectedAsync(exception);
    }
}

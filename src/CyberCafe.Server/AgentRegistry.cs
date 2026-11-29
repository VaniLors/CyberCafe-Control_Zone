using System.Collections.Concurrent;
using CyberCafe.Contracts;

namespace CyberCafe.Server;

public sealed record AgentConnection(
    int ResourceId,
    string ResourceCode,
    string ConnectionId,
    string MachineName,
    string? IpAddress,
    string AgentVersion,
    DateTimeOffset ConnectedAt,
    DateTimeOffset LastSeenAt,
    AgentRuntimeState State,
    int? SessionId,
    int? RemainingSeconds);

/// <summary>
/// Registro en memoria de los agentes conectados. El estado "online" es en vivo:
/// si la red se cae, el agente se marca desconectado pero la sesión sigue viva
/// (el agente continúa contando localmente).
/// </summary>
public sealed class AgentRegistry
{
    private readonly ConcurrentDictionary<int, AgentConnection> _byResource = new();

    public event Action? Changed;

    public AgentConnection? Register(AgentConnection connection)
    {
        _byResource.AddOrUpdate(
            connection.ResourceId,
            connection,
            (_, _) => connection);

        Changed?.Invoke();
        return connection;
    }

    public AgentConnection? Unregister(string connectionId)
    {
        var match = _byResource.Values.FirstOrDefault(x => x.ConnectionId == connectionId);
        if (match is null)
        {
            return null;
        }

        if (_byResource.TryRemove(
                new KeyValuePair<int, AgentConnection>(match.ResourceId, match)))
        {
            Changed?.Invoke();
            return match;
        }

        return null;
    }

    public void UpdateHeartbeat(
        string connectionId,
        AgentRuntimeState state,
        int? sessionId,
        int? remainingSeconds)
    {
        var match = _byResource.Values.FirstOrDefault(x => x.ConnectionId == connectionId);
        if (match is null)
        {
            return;
        }

        var updated = match with
        {
            LastSeenAt = DateTimeOffset.UtcNow,
            State = state,
            SessionId = sessionId,
            RemainingSeconds = remainingSeconds,
        };

        _byResource.TryUpdate(updated.ResourceId, updated, match);
    }

    public AgentConnection? Get(int resourceId)
        => _byResource.GetValueOrDefault(resourceId);

    public AgentConnection? GetByCode(string resourceCode)
        => _byResource.Values.FirstOrDefault(x =>
            string.Equals(x.ResourceCode, resourceCode, StringComparison.OrdinalIgnoreCase));

    public bool IsOnline(int resourceId)
        => _byResource.ContainsKey(resourceId);

    public int OnlineCount => _byResource.Count;
}

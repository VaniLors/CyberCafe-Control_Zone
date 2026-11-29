using System.Collections.Concurrent;
using CyberCafe.Contracts;

namespace CyberCafe.Server;

/// <summary>Última imagen recibida de la pantalla de un agente.</summary>
public sealed record ScreenFrameView(
    byte[] Png,
    DateTimeOffset CapturedAtUtc,
    string? ForegroundProcess,
    string? WindowTitle,
    bool Suspicious);

/// <summary>
/// Guarda en memoria el último fotograma de cada PC. No se persiste en disco:
/// es un dato en vivo y desaparece al cerrar la central o al detener el monitoreo.
/// </summary>
public sealed class ScreenMonitorService
{
    private readonly ConcurrentDictionary<int, ScreenFrameView> _frames = new();

    public event Action<int>? FrameReceived;

    public void Update(int resourceId, ScreenFrameView frame)
    {
        _frames[resourceId] = frame;
        FrameReceived?.Invoke(resourceId);
    }

    public ScreenFrameView? Get(int resourceId)
        => _frames.GetValueOrDefault(resourceId);

    public void Clear(int resourceId)
        => _frames.TryRemove(resourceId, out _);

    public bool IsSuspiciousChange(int resourceId, string? process)
    {
        var previous = Get(resourceId);
        return AgentDefaults.IsSuspicious(process)
               && (previous is null
                   || !previous.Suspicious
                   || !string.Equals(previous.ForegroundProcess, process, StringComparison.OrdinalIgnoreCase));
    }
}

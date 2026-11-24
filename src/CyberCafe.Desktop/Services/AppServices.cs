using CyberCafe.Server;

namespace CyberCafe.Desktop.Services;

public sealed class AppServices : IAsyncDisposable
{
    private bool _initialized;

    public AppServices()
    {
        Ui = new UiService(this);
    }

    public CentralHost Host { get; } = new();
    public CentralService Central => Host.Service;
    public SessionContext Session { get; } = new();
    public DesktopSessionStore SessionStore { get; } = new();
    public UiService Ui { get; }
    public AlarmPlayer Alarm { get; } = new();

    /// <summary>
    /// Permite el cierre real de una ventana en los flujos controlados (cerrar sesión o
    /// salir desde la bandeja). Un clic en la X normal solo oculta la ventana.
    /// </summary>
    public bool AllowWindowClose { get; set; }

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        if (_initialized)
        {
            return;
        }

        await Host.StartAsync(cancellationToken);
        _initialized = true;
    }

    public async ValueTask DisposeAsync()
    {
        Alarm.Dispose();
        await Host.DisposeAsync();
    }
}

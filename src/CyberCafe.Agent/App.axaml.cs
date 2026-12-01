using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using CyberCafe.Agent.Services;
using CyberCafe.Agent.Views;

namespace CyberCafe.Agent;

public partial class App : Application
{
    private AgentTrayController? _tray;
    private AgentRuntime? _runtime;
    private LockWindow? _lockWindow;
    private SessionMiniWindow? _miniWindow;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            _tray = new AgentTrayController(OpenMiniWindow, ShowLockWindow, EndMaintenanceFromTray);
            DataContext = _tray;

            var store = new AgentConfigStore();
            var config = store.LoadConfig();

            if (config is null)
            {
                var setup = new SetupWindow(store, null);
                setup.Saved += saved => ShowAgent(desktop, store, saved);
                desktop.MainWindow = setup;
            }
            else
            {
                ShowAgent(desktop, store, config);
            }
        }

        base.OnFrameworkInitializationCompleted();
    }

    private void ShowAgent(
        IClassicDesktopStyleApplicationLifetime desktop,
        AgentConfigStore store,
        AgentConfig config)
    {
        var runtime = new AgentRuntime(store, config);
        _runtime = runtime;
        _tray?.Attach(runtime);

        var window = new LockWindow(runtime, store);
        _lockWindow = window;

        window.Closed += async (_, _) => await runtime.DisposeAsync();

        desktop.MainWindow = window;
        window.Show();

        // El agente vive en la bandeja: cerrar u ocultar la ventana de bloqueo
        // no debe terminar el proceso. Solo se sale con una orden explícita.
        desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        desktop.ShutdownRequested += (_, _) => window.PrepareForShutdown();
    }

    private void OpenMiniWindow()
    {
        if (_runtime is null)
        {
            return;
        }

        _miniWindow ??= new SessionMiniWindow(_runtime);
        _miniWindow.Show();
        _miniWindow.Activate();
    }

    private void ShowLockWindow()
    {
        if (_lockWindow is null)
        {
            return;
        }

        _lockWindow.ForceShow();
    }

    private async void EndMaintenanceFromTray()
    {
        if (_runtime is null || _lockWindow is null || !_runtime.IsMaintenance)
        {
            return;
        }

        // La ventana de bloqueo está oculta durante el mantenimiento. Antes de abrir
        // un diálogo hay que mostrarla: Avalonia no permite un diálogo modal sobre
        // una ventana oculta y eso terminaba cerrando el proceso.
        try
        {
            _lockWindow.ForceShow();

            var password = await new PasswordPromptWindow(
                    "Terminar mantenimiento",
                    "Ingresa la clave del dueño para terminar el mantenimiento y bloquear la PC.",
                    "Terminar mantenimiento")
                .ShowDialog<string?>(_lockWindow);

            if (string.IsNullOrEmpty(password))
            {
                _lockWindow.ReleaseForceShow();
                return;
            }

            var result = await _runtime.EndMaintenanceAsync(password);
            if (!result.Success)
            {
                await new MessageWindow("No se pudo terminar el mantenimiento", result.Message)
                    .ShowDialog(_lockWindow);
            }
        }
        catch (Exception ex)
        {
            if (_lockWindow.IsVisible)
            {
                await new MessageWindow("No se pudo terminar el mantenimiento", ex.Message)
                    .ShowDialog(_lockWindow);
            }
        }
    }
}

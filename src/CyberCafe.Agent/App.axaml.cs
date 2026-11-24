using Avalonia;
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
            _tray = new AgentTrayController(OpenMiniWindow, ShowLockWindow);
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
}

using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using CyberCafe.Desktop.Services;
using CyberCafe.Desktop.Views;

namespace CyberCafe.Desktop;

public partial class App : Application
{
    private AppServices? _services;
    private CentralTrayController? _tray;
    private bool _disposeStarted;
    private bool _shuttingDown;

    internal static DesktopSingleInstance? SingleInstance { get; set; }

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            _services = new AppServices();
            _tray = new CentralTrayController(
                _services.Session,
                ShowMainWindow,
                ExitAsync);
            DataContext = _tray;

            SingleInstance?.SetActivateHandler(
                () => Dispatcher.UIThread.Post(ShowMainWindow));

            desktop.MainWindow = new LoginWindow(_services);
            desktop.ShutdownRequested += OnShutdownRequested;
        }

        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>
    /// La X de cualquier ventana del central solo la oculta. El icono de bandeja la reabre.
    /// </summary>
    internal static void AttachHideToTray(Window window)
    {
        window.Closing += OnWindowClosing;
    }

    private static void OnWindowClosing(object? sender, CancelEventArgs e)
    {
        if (Current is not App app || app._services is null || app._shuttingDown)
        {
            return;
        }

        if (app._services.AllowWindowClose)
        {
            app._services.AllowWindowClose = false;
            return;
        }

        // En Linux la bandeja depende del escritorio (Hyprland/GNOME pueden no mostrarla),
        // así que ahí la X sigue cerrando de verdad para no dejar la ventana atrapada.
        if (!OperatingSystem.IsWindows() && !OperatingSystem.IsMacOS())
        {
            return;
        }

        if (sender is not Window window)
        {
            return;
        }

        e.Cancel = true;
        window.Hide();
        window.ShowInTaskbar = false;
    }

    private void ShowMainWindow()
    {
        if (ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop ||
            _services is null)
        {
            return;
        }

        var window = desktop.MainWindow ?? new LoginWindow(_services);
        desktop.MainWindow = window;
        window.ShowInTaskbar = true;
        window.Show();
        window.Activate();
    }

    private async Task ExitAsync()
    {
        if (_services is null ||
            ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop)
        {
            return;
        }

        ShowMainWindow();
        var confirmed = await _services.Ui.ConfirmAsync(
            "Salir del programa",
            "Se cerrarán los turnos abiertos y los agentes dejarán de conectarse. ¿Seguro que quieres salir?",
            "Sí, salir");
        if (!confirmed)
        {
            return;
        }

        _shuttingDown = true;
        _services.AllowWindowClose = true;
        desktop.Shutdown();
    }

    private async void OnShutdownRequested(object? sender, ShutdownRequestedEventArgs e)
    {
        if (_services is null)
        {
            return;
        }

        if (_disposeStarted)
        {
            return;
        }

        e.Cancel = true;
        await DisposeServicesAsync();
        SingleInstance?.Dispose();

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.Shutdown();
        }
    }

    private async Task DisposeServicesAsync()
    {
        if (_services is null || _disposeStarted)
        {
            return;
        }

        _disposeStarted = true;
        try
        {
            await _services.DisposeAsync();
        }
        catch
        {
            // El cierre no debe quedarse colgado si el host ya se había detenido.
        }
    }
}

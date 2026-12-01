using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using CyberCafe.Agent.Services;

namespace CyberCafe.Agent.Views;

public partial class LockWindow : Window
{
    private readonly AgentRuntime _runtime;
    private readonly AgentConfigStore _store;
    private bool _allowClose;
    private bool _hiddenWhileUnlocked;
    private bool _forceVisible;

    public LockWindow()
        : this(CreateDesignerSession())
    {
    }

    private LockWindow((AgentRuntime Runtime, AgentConfigStore Store) session)
        : this(session.Runtime, session.Store)
    {
    }

    private static (AgentRuntime Runtime, AgentConfigStore Store) CreateDesignerSession()
    {
        var store = new AgentConfigStore();
        var config = store.LoadConfig()
            ?? new AgentConfig("127.0.0.1", 5080, "PC-01", "DEMO", Environment.MachineName);

        return (new AgentRuntime(store, config), store);
    }

    public LockWindow(AgentRuntime runtime, AgentConfigStore store)
    {
        _runtime = runtime;
        _store = store;

        InitializeComponent();
        DataContext = runtime;

        _runtime.PropertyChanged += OnRuntimePropertyChanged;

        Opened += (_, _) =>
        {
            _runtime.Start();
            UpdateWindowVisibility();
            Activate();
        };

        Closing += (_, e) =>
        {
            if (!_allowClose)
            {
                e.Cancel = true;
            }
        };

        Closed += (_, _) => _runtime.PropertyChanged -= OnRuntimePropertyChanged;
    }

    public void PrepareForShutdown()
    {
        _allowClose = true;
    }

    /// <summary>
    /// Muestra la pantalla de bloqueo desde el menú de la bandeja, aunque haya
    /// una sesión activa. Permite al dueño recuperar el control de la PC.
    /// </summary>
    public void ForceShow()
    {
        _forceVisible = true;
        WindowState = WindowState.FullScreen;
        Show();
        Activate();
    }

    /// <summary>
    /// Suelta la visualización forzada. Si sigue en mantenimiento o sesión,
    /// la ventana vuelve a ocultarse; si está bloqueada, se queda visible.
    /// </summary>
    public void ReleaseForceShow()
    {
        _forceVisible = false;
        UpdateWindowVisibility();
    }

    private void OnRuntimePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is null or "" or nameof(AgentRuntime.IsMaintenance) or nameof(AgentRuntime.State))
        {
            Dispatcher.UIThread.Post(UpdateWindowVisibility);
        }
    }

    private void UpdateWindowVisibility()
    {
        if (_runtime.IsLocked)
        {
            _forceVisible = false;
        }

        if (!_forceVisible && (_runtime.IsMaintenance || _runtime.IsInSession))
        {
            if (IsVisible)
            {
                _hiddenWhileUnlocked = true;
                Hide();
            }

            return;
        }

        if (_hiddenWhileUnlocked || !IsVisible)
        {
            _hiddenWhileUnlocked = false;
            WindowState = WindowState.FullScreen;
            Show();
            Activate();
        }
    }

    private async void OnMaintenance(object? sender, RoutedEventArgs e)
    {
        var password = await new PasswordPromptWindow(
                "Desbloquear para mantenimiento",
                "La PC quedará libre durante 30 minutos para revisión técnica. Escribe la clave del dueño.",
                "Desbloquear")
            .ShowDialog<string?>(this);

        if (string.IsNullOrEmpty(password))
        {
            return;
        }

        var result = await _runtime.RequestMaintenanceAsync(password);
        if (!result.Success)
        {
            await ShowMessage("No se pudo desbloquear", result.Message);
        }
    }

    private async void OnEndMaintenance(object? sender, RoutedEventArgs e)
    {
        var password = await new PasswordPromptWindow(
                "Terminar mantenimiento",
                "Ingresa la clave del dueño para terminar el mantenimiento y bloquear la PC.",
                "Terminar mantenimiento")
            .ShowDialog<string?>(this);

        if (string.IsNullOrEmpty(password))
        {
            return;
        }

        var result = await _runtime.EndMaintenanceAsync(password);
        if (!result.Success)
        {
            await ShowMessage("No se pudo terminar el mantenimiento", result.Message);
        }
    }

    private async void OnConfigure(object? sender, RoutedEventArgs e)
    {
        if (_runtime.IsOnline)
        {
            var password = await new PasswordPromptWindow(
                    "Configurar equipo",
                    "Escribe la clave del dueño para cambiar la IP de la central, el código o la clave de agente.",
                    "Abrir configuración")
                .ShowDialog<string?>(this);

            if (string.IsNullOrEmpty(password))
            {
                return;
            }

            var check = await _runtime.VerifyOwnerAsync(password);
            if (!check.Success)
            {
                await ShowMessage("No autorizado", check.Message);
                return;
            }
        }
        else
        {
            var proceed = await new ConfirmWindow(
                    "Configurar sin conexión",
                    "No hay conexión con la central, así que no se puede verificar la clave del dueño. Abre la configuración solo si eres el dueño o el técnico autorizado. ¿Continuar?",
                    "Abrir configuración")
                .ShowDialog<bool>(this);

            if (!proceed)
            {
                return;
            }
        }

        var saved = await new SetupWindow(_store, _runtime.Config).ShowDialog<bool>(this);
        if (!saved)
        {
            return;
        }

        var config = _store.LoadConfig();
        if (config is null)
        {
            await ShowMessage("Configuración incompleta", "No se pudo leer la configuración guardada.");
            return;
        }

        await _runtime.ReconfigureAsync(config);
    }

    private async Task ShowMessage(string title, string message)
    {
        if (IsVisible)
        {
            await new MessageWindow(title, message).ShowDialog(this);
        }
    }
}

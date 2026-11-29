namespace CyberCafe.Desktop.Services;

/// <summary>
/// Garantiza una sola central por equipo. La primera instancia toma un mutex global y
/// escucha un evento; cualquier otra apertura avisa por ese evento y termina sin crear
/// servicios ni ventanas nuevas. La ventana original se trae al frente.
/// </summary>
internal sealed class DesktopSingleInstance : IDisposable
{
    private const string MutexName = "CyberCafeControl_Central_SingleInstance_Mutex";
    private const string ActivateEventName = "CyberCafeControl_Central_SingleInstance_Activate";

    private readonly object _gate = new();
    private readonly CancellationTokenSource _cts = new();
    private Mutex? _mutex;
    private EventWaitHandle? _activateEvent;
    private Action? _activate;
    private bool _activationPending;
    private bool _disposed;

    private static NamedWaitHandleOptions MachineWideOptions => new()
    {
        CurrentUserOnly = false,
        CurrentSessionOnly = false
    };

    /// <summary>
    /// Intenta convertirse en la instancia principal. Devuelve <see langword="false"/>
    /// cuando ya hay otra central abierta.
    /// </summary>
    public bool TryBecomePrimary()
    {
        // En Linux/macOS se respeta el comportamiento de escritorio habitual para no
        // dejar ventanas atrapadas. El guard es para los equipos Windows del local.
        if (!OperatingSystem.IsWindows())
        {
            return true;
        }

        try
        {
            _mutex = new Mutex(false, MutexName, MachineWideOptions, out var createdNew);
            if (!createdNew)
            {
                _mutex.Dispose();
                _mutex = null;
                return false;
            }

            _activateEvent = new EventWaitHandle(
                false,
                EventResetMode.AutoReset,
                ActivateEventName,
                MachineWideOptions,
                out _);

            _ = Task.Run(Listen);
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            // Si la directiva de Windows impide crear objetos globales, se permite
            // arrancar antes que dejar al usuario sin central.
            Dispose();
            return true;
        }
        catch (WaitHandleCannotBeOpenedException)
        {
            Dispose();
            return true;
        }
        catch (IOException)
        {
            Dispose();
            return true;
        }
    }

    /// <summary>
    /// Avisa a la instancia principal para que traiga su ventana al frente.
    /// </summary>
    public void SignalPrimary()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        Mutex? mutex = null;
        EventWaitHandle? activate = null;
        try
        {
            var options = MachineWideOptions;

            // Mantener el mutex abierto evita que se destruya mientras se señala.
            mutex = new Mutex(false, MutexName, options, out _);
            activate = new EventWaitHandle(
                false,
                EventResetMode.AutoReset,
                ActivateEventName,
                options,
                out _);
            activate.Set();
        }
        catch
        {
            // Si no se puede avisar, la segunda instancia simplemente termina.
        }
        finally
        {
            activate?.Dispose();
            mutex?.Dispose();
        }
    }

    /// <summary>
    /// Registra qué hacer cuando otra apertura pide mostrar la ventana. Si llegó una
    /// señal antes de que la aplicación estuviera lista, se reproduce al registrarla.
    /// </summary>
    public void SetActivateHandler(Action handler)
    {
        var invokeNow = false;
        lock (_gate)
        {
            _activate = handler;
            invokeNow = _activationPending;
        }

        if (invokeNow)
        {
            handler();
        }
    }

    private void Listen()
    {
        var activate = _activateEvent;
        if (activate is null)
        {
            return;
        }

        while (!_cts.IsCancellationRequested)
        {
            bool signaled;
            try
            {
                signaled = activate.WaitOne(200);
            }
            catch (ObjectDisposedException)
            {
                // El programa se está cerrando; no hay ventana que traer al frente.
                return;
            }

            if (signaled)
            {
                RequestActivation();
            }
        }
    }

    private void RequestActivation()
    {
        Action? handler;
        lock (_gate)
        {
            _activationPending = true;
            handler = _activate;
        }

        handler?.Invoke();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _cts.Cancel();
        _activateEvent?.Dispose();
        _mutex?.Dispose();
        _cts.Dispose();
    }
}

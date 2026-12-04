namespace CyberCafe.Agent.Services;

/// <summary>
/// Garantiza un solo agente por equipo. La primera instancia toma un mutex y escucha
/// una señal; cualquier apertura posterior avisa por esa señal y termina sin crear
/// servicios ni ventanas nuevas. La instancia original trae su ventana al frente.
/// </summary>
internal sealed class AgentSingleInstance : IDisposable
{
    private const string MutexName = "CyberCafeControl_Agent_SingleInstance_Mutex";
    private const string ActivateEventName = "CyberCafeControl_Agent_SingleInstance_Activate";

    private static string SignalFilePath => Path.Combine(
        Path.GetTempPath(),
        $"CyberCafeControl_Agent_{Environment.UserName}_Activate");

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
    /// cuando ya hay otro agente abierto.
    /// </summary>
    public bool TryBecomePrimary()
    {
        try
        {
            _mutex = new Mutex(false, MutexName, MachineWideOptions, out var createdNew);
            if (!createdNew)
            {
                _mutex.Dispose();
                _mutex = null;
                return false;
            }

            if (OperatingSystem.IsWindows())
            {
                _activateEvent = new EventWaitHandle(
                    false,
                    EventResetMode.AutoReset,
                    ActivateEventName,
                    MachineWideOptions,
                    out _);
            }
            else
            {
                // En Linux/macOS los eventos con nombre no son compatibles. Se usa
                // un archivo de señal que la instancia principal vigila.
                TryDeleteSignalFile();
            }

            _ = Task.Run(Listen);
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            // Si el sistema impide crear objetos globales, se permite arrancar
            // antes que dejar el equipo sin agente.
            Dispose();
            return true;
        }
        catch (WaitHandleCannotBeOpenedException)
        {
            Dispose();
            return true;
        }
        catch (PlatformNotSupportedException)
        {
            // Si el sistema no soporta el mutex con nombre, se permite arrancar
            // antes que dejar el equipo sin agente.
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
        if (OperatingSystem.IsWindows())
        {
            SignalPrimaryEvent();
            return;
        }

        try
        {
            File.WriteAllText(SignalFilePath, DateTime.UtcNow.ToString("O"));
        }
        catch
        {
            // Si no se puede avisar, la segunda instancia simplemente termina.
        }
    }

    private static void SignalPrimaryEvent()
    {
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
        if (OperatingSystem.IsWindows())
        {
            ListenEvent();
            return;
        }

        ListenSignalFile();
    }

    private void ListenEvent()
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

    private void ListenSignalFile()
    {
        while (!_cts.IsCancellationRequested)
        {
            try
            {
                if (File.Exists(SignalFilePath))
                {
                    File.Delete(SignalFilePath);
                    RequestActivation();
                }
            }
            catch
            {
                // Si el archivo no se puede leer o borrar, se reintenta en el
                // siguiente ciclo sin tumbar al agente.
            }

            try
            {
                _cts.Token.WaitHandle.WaitOne(200);
            }
            catch (ObjectDisposedException)
            {
                // El programa se está cerrando.
                return;
            }
        }
    }

    private static void TryDeleteSignalFile()
    {
        try
        {
            if (File.Exists(SignalFilePath))
            {
                File.Delete(SignalFilePath);
            }
        }
        catch
        {
            // Una señal vieja no debe impedir que arranque el agente.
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

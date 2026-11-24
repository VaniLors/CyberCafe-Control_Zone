using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CyberCafe.Desktop.Services;

/// <summary>
/// Icono de bandeja del central. Al cerrar la ventana el programa sigue vivo para no
/// perder el turno ni desconectar a los agentes; desde aquí se reabre o se sale de verdad.
/// </summary>
public sealed partial class CentralTrayController : ObservableObject
{
    private readonly SessionContext _session;
    private readonly Action _open;
    private readonly Func<Task> _exit;

    public CentralTrayController(SessionContext session, Action open, Func<Task> exit)
    {
        _session = session;
        _open = open;
        _exit = exit;

        OpenCommand = new RelayCommand(() => _open());
        ExitCommand = new AsyncRelayCommand(() => _exit());

        _session.Changed += () => OnPropertyChanged(nameof(ToolTipText));
    }

    public string ToolTipText
    {
        get
        {
            if (_session.Employee is null)
            {
                return "CyberCafé Central · sigue activo en la bandeja";
            }

            var shift = _session.Shift is null
                ? "sin turno abierto"
                : "turno abierto";
            return $"CyberCafé Central · {_session.Employee.DisplayName} · {shift}";
        }
    }

    public IRelayCommand OpenCommand { get; }

    public IRelayCommand ExitCommand { get; }
}

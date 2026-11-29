using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CyberCafe.Agent.Services;

/// <summary>
/// DataContext del icono de bandeja. Se enlaza en App.axaml y abre la miniventana
/// sin necesidad de que la ventana de bloqueo esté visible.
/// </summary>
public sealed partial class AgentTrayController : ObservableObject
{
    private readonly Action _openMini;
    private readonly Action _showLock;
    private readonly Action _endMaintenance;
    private AgentRuntime? _runtime;

    public AgentTrayController(Action openMini, Action showLock, Action endMaintenance)
    {
        _openMini = openMini;
        _showLock = showLock;
        _endMaintenance = endMaintenance;
        OpenMiniCommand = new RelayCommand(() => _openMini());
        ShowLockCommand = new RelayCommand(() => _showLock());
        EndMaintenanceCommand = new RelayCommand(() => _endMaintenance());
    }

    public string ToolTipText => _runtime?.TrayToolTip ?? "CyberCafé · Agente";

    public bool IsMaintenance => _runtime?.IsMaintenance == true;

    public IRelayCommand OpenMiniCommand { get; }

    public IRelayCommand ShowLockCommand { get; }

    public IRelayCommand EndMaintenanceCommand { get; }

    public void Attach(AgentRuntime runtime)
    {
        if (ReferenceEquals(_runtime, runtime))
        {
            return;
        }

        if (_runtime is not null)
        {
            _runtime.PropertyChanged -= OnRuntimePropertyChanged;
        }

        _runtime = runtime;
        _runtime.PropertyChanged += OnRuntimePropertyChanged;
        OnPropertyChanged(nameof(ToolTipText));
        OnPropertyChanged(nameof(IsMaintenance));
    }

    private void OnRuntimePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is null or "" or nameof(AgentRuntime.TrayToolTip))
        {
            OnPropertyChanged(nameof(ToolTipText));
        }

        if (e.PropertyName is null or "" or nameof(AgentRuntime.IsMaintenance) or nameof(AgentRuntime.State))
        {
            OnPropertyChanged(nameof(IsMaintenance));
        }
    }
}

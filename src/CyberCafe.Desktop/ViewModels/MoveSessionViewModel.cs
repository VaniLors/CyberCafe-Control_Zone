using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CyberCafe.Contracts;
using CyberCafe.Desktop.Services;
using CyberCafe.Domain;

namespace CyberCafe.Desktop.ViewModels;

/// <summary>
/// Elige otra máquina del mismo módulo para continuar la sesión activa.
/// El tiempo y el cobro se mantienen; solo cambia el equipo.
/// </summary>
public partial class MoveSessionViewModel : ObservableObject
{
    private readonly AppServices _services;
    private readonly UiService _ui;
    private readonly ResourceView _source;

    public MoveSessionViewModel(AppServices services, UiService ui, ResourceView source)
    {
        _services = services;
        _ui = ui;
        _source = source;
    }

    public event Action<bool>? CloseRequested;

    public ObservableCollection<ResourceView> Targets { get; } = [];

    public string Title => $"Cambiar {ModuleLabel}";
    public string ModuleLabel => _source.Type switch
    {
        ResourceType.Pc => "PC",
        ResourceType.Billar => "billar",
        ResourceType.Ps5 => "consola",
        _ => "equipo",
    };

    public string DetailText =>
        $"{_source.Code} · el tiempo y el cobro se mantienen · elige otro {ModuleLabel} libre.";

    public bool HasTargets => Targets.Count > 0;

    [ObservableProperty]
    private ResourceView? _selectedTarget;

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    [ObservableProperty]
    private bool _hasError;

    public bool HasStatus => !string.IsNullOrWhiteSpace(StatusMessage);

    partial void OnStatusMessageChanged(string value) => OnPropertyChanged(nameof(HasStatus));

    public async Task LoadAsync()
    {
        var employeeId = _services.Session.EmployeeId;
        if (employeeId is null)
        {
            Fail("No hay una persona de turno válida.");
            return;
        }

        var snapshot = await _services.Central.GetSnapshotAsync(employeeId.Value);
        Targets.Clear();

        foreach (var resource in snapshot.Resources
                     .Where(x => x.Type == _source.Type
                                 && x.IsActive
                                 && x.Id != _source.Id
                                 && x.SessionId is null
                                 && (x.Type != ResourceType.Pc || x.AgentOnline))
                     .OrderBy(x => x.Code, StringComparer.OrdinalIgnoreCase))
        {
            Targets.Add(resource);
        }

        OnPropertyChanged(nameof(HasTargets));
        if (Targets.Count == 0)
        {
            Fail($"No hay otro {ModuleLabel} libre y conectado en este momento.");
        }
    }

    [RelayCommand]
    private async Task ConfirmAsync()
    {
        var target = SelectedTarget;
        if (target is null)
        {
            Fail($"Elige el {ModuleLabel} de destino.");
            return;
        }

        var employeeId = _services.Session.EmployeeId;
        if (employeeId is null || _source.SessionId is null)
        {
            Fail("La sesión ya no está disponible.");
            return;
        }

        var result = await _services.Central.MoveSessionAsync(
            new MoveSessionRequest(_source.SessionId.Value, target.Id, employeeId.Value));

        if (!result.Success)
        {
            Fail(result.Message);
            return;
        }

        await _ui.MessageAsync("Sesión movida", result.Message);
        CloseRequested?.Invoke(true);
    }

    [RelayCommand]
    private void Cancel() => CloseRequested?.Invoke(false);

    private void Fail(string message)
    {
        StatusMessage = message;
        HasError = true;
    }
}

using System.Collections.ObjectModel;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CyberCafe.Contracts;
using CyberCafe.Desktop.Services;

namespace CyberCafe.Desktop.ViewModels;

/// <summary>Una venta suelta del módulo Otros servicios (impresión, fotocopia, etc.).</summary>
public sealed class OtherServiceRowViewModel
{
    public OtherServiceRowViewModel(ShiftActivityView view) => View = view;

    public ShiftActivityView View { get; }

    public string TimeText => Fmt.Time(View.At);
    public string TitleText => View.Title;
    public string DetailText => View.Detail;
    public string AmountText => Fmt.Money(View.Amount);
    public IBrush AmountBrush => View.Amount < 0 ? Palette.Warning : Palette.Success;
}

/// <summary>
/// Módulo independiente para cobros sueltos. Antes vivía como un botón en Caja y turnos;
/// ahora tiene su propia pantalla, su historial y su PDF.
/// </summary>
public partial class OtherServicesViewModel : ObservableObject
{
    private const string ModuleName = "Otros servicios";

    private readonly UiService _ui;
    private readonly Func<Task> _refresh;
    private readonly ShiftReportService _reports = new();

    private ShiftSummaryView? _shift;
    private IReadOnlyList<ShiftActivityView> _activities = [];

    public OtherServicesViewModel(AppServices services, UiService ui, Func<Task> refresh)
    {
        _ui = ui;
        _refresh = refresh;
    }

    public ObservableCollection<OtherServiceRowViewModel> Services { get; } = [];

    [ObservableProperty]
    private bool _hasShift;

    public string ShiftText => _shift is null
        ? "Sin turno abierto"
        : $"Turno de {_shift.EmployeeName} · abierto {Fmt.Date(_shift.OpenedAt)}";

    public string SummaryText => _shift is null
        ? "Abre un turno en Caja y turnos para poder registrar servicios."
        : $"{Services.Count} servicio(s) registrados en este turno · {TotalText}";

    public string TotalText => Fmt.Money(_activities.Sum(x => x.Amount));

    public bool IsEmpty => Services.Count == 0;

    public void ApplySnapshot(CentralSnapshot snapshot)
    {
        _shift = snapshot.CurrentShift;
        HasShift = _shift is not null;
        _activities = ShiftReportService.OtherServicesForModule(snapshot.CurrentShiftDetail);

        Services.Clear();
        foreach (var activity in _activities)
        {
            Services.Add(new OtherServiceRowViewModel(activity));
        }

        OnPropertyChanged(string.Empty);
    }

    /// <summary>Cobra un servicio suelto (impresión, fotocopias, etc.).</summary>
    [RelayCommand(CanExecute = nameof(HasShift))]
    private async Task AddServiceAsync()
    {
        if (await _ui.RegisterOtherServiceAsync())
        {
            await _refresh();
        }
    }

    /// <summary>Genera el PDF solo con los servicios sueltos del turno abierto.</summary>
    [RelayCommand(CanExecute = nameof(HasShift))]
    private async Task GenerateReportAsync()
    {
        if (_shift is null)
        {
            return;
        }

        try
        {
            var path = _reports.GenerateModuleAndSave(
                ModuleName,
                _shift,
                Array.Empty<ShiftSessionView>(),
                _activities);

            await _ui.MessageAsync(
                "Historial generado",
                $"El historial de {ModuleName} del turno se guardó en Descargas:\n\n{path}\n\n" +
                $"Incluye {_activities.Count} servicio(s) cobrados en este turno.");
        }
        catch (Exception ex)
        {
            await _ui.MessageAsync(
                "No se pudo generar el historial",
                $"Ocurrió un error al guardar el PDF:\n\n{ex.Message}");
        }
    }
}

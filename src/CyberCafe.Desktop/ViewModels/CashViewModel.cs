using System.Collections.ObjectModel;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CyberCafe.Contracts;
using CyberCafe.Desktop.Services;
using CyberCafe.Domain;

namespace CyberCafe.Desktop.ViewModels;

public sealed partial class ShiftRowViewModel
{
    private readonly Action<ShiftSummaryView> _generateReport;

    public ShiftRowViewModel(
        ShiftSummaryView view,
        Action<ShiftSummaryView> generateReport)
    {
        View = view;
        _generateReport = generateReport;
    }

    public ShiftSummaryView View { get; }

    [RelayCommand]
    private void GenerateReport() => _generateReport(View);

    public int ShiftId => View.ShiftId;
    public string Employee => View.EmployeeName;
    public string OpenedText => Fmt.Date(View.OpenedAt);
    public string StatusText => View.Status == ShiftStatus.Open ? "Abierto" : "Cerrado";

    public IBrush StatusBrush => View.Status == ShiftStatus.Open ? Palette.Success : Palette.Slate;

    public string TotalText => Fmt.Money(View.TotalSales);
    public string ExpectedText => Fmt.Money(View.ExpectedCash);

    public string DifferenceText => View.Difference is null
        ? "—"
        : Fmt.SignedMoney(View.Difference.Value, "+");

    public IBrush DifferenceBrush => View.Difference switch
    {
        null => Palette.Muted,
        0 => Palette.Success,
        _ => Palette.Warning,
    };
}

/// <summary>Una sesión del turno con la hora de entrada, salida y lo que cobró.</summary>
public sealed class ShiftSessionRowViewModel
{
    public ShiftSessionRowViewModel(ShiftSessionView view) => View = view;

    public ShiftSessionView View { get; }

    public string ResourceText => View.ResourceName;
    public string TypeText => Options.TypeLabel(View.Type);
    public string EmployeeText => View.EmployeeName;

    public string TimeText => View.EndedAt is null
        ? $"{Fmt.Time(View.StartedAt)} · en curso"
        : $"{Fmt.Time(View.StartedAt)} – {Fmt.Time(View.EndedAt)}";

    public string AmountText => View.Amount > 0 ? Fmt.Money(View.Amount) : "—";

    public string StatusText => View.Status switch
    {
        SessionStatus.Active => "En curso",
        SessionStatus.Finished => "Finalizada",
        _ => "Cancelada",
    };

    public IBrush StatusBrush => View.Status switch
    {
        SessionStatus.Active => Palette.Success,
        SessionStatus.Finished => Palette.Muted,
        _ => Palette.Warning,
    };
}

/// <summary>Una venta o movimiento de efectivo del turno.</summary>
public sealed class ShiftActivityRowViewModel
{
    public ShiftActivityRowViewModel(ShiftActivityView view) => View = view;

    public ShiftActivityView View { get; }

    public string TimeText => Fmt.Time(View.At);
    public string TitleText => View.Title;
    public string DetailText => View.Detail;
    public string AmountText => Fmt.Money(View.Amount);
    public IBrush AmountBrush => View.Amount < 0 ? Palette.Warning : Palette.Success;
}

/// <summary>Producto anotado al abrir el turno por el personal.</summary>
public sealed class ProductCountRowViewModel
{
    public ProductCountRowViewModel(ProductCountView view) => View = view;

    public ProductCountView View { get; }

    public string ProductText => View.ProductName;
    public string QuantityText => $"×{View.Quantity}";
}

public partial class CashViewModel : ObservableObject
{
    private readonly AppServices _services;
    private readonly UiService _ui;
    private readonly Func<Task> _refresh;
    private readonly ShiftReportService _reports = new();

    public CashViewModel(AppServices services, UiService ui, Func<Task> refresh)
    {
        _services = services;
        _ui = ui;
        _refresh = refresh;
    }

    public ObservableCollection<ShiftRowViewModel> RecentShifts { get; } = [];
    public ObservableCollection<ShiftSessionRowViewModel> ShiftSessions { get; } = [];
    public ObservableCollection<ShiftActivityRowViewModel> ShiftActivities { get; } = [];
    public ObservableCollection<ProductCountRowViewModel> InitialProductCounts { get; } = [];

    [ObservableProperty]
    private ShiftSummaryView? _shift;

    private ShiftDetailView? _detail;

    public ShiftDetailView? Detail => _detail;

    public bool HasShift => Shift is not null;

    public string ShiftTitle => Shift is null
        ? "Sin turno abierto"
        : $"Turno de {Shift.EmployeeName} · abierto {Fmt.Date(Shift.OpenedAt)}";

    public string ExpectedCashText => Shift is null ? "—" : Fmt.Money(Shift.ExpectedCash);
    public string OpeningCashText => Shift is null ? "—" : Fmt.Money(Shift.OpeningCash);
    public string CashSalesText => Shift is null ? "—" : Fmt.Money(Shift.CashSales);
    public string QrSalesText => Shift is null ? "—" : Fmt.Money(Shift.QrSales);
    public string SessionSalesText => Shift is null ? "—" : Fmt.Money(Shift.SessionSales);
    public string ProductSalesText => Shift is null ? "—" : Fmt.Money(Shift.ProductSales);

    /// <summary>Caja chica: efectivo que entró por ventas durante el turno.</summary>
    public string PettyCashText => CashSalesText;

    public string PcSalesText => Detail is null ? "—" : Fmt.Money(Detail.SessionSalesPc);
    public string BillarSalesText => Detail is null ? "—" : Fmt.Money(Detail.SessionSalesBillar);
    public string ConsolasSalesText => Detail is null ? "—" : Fmt.Money(Detail.SessionSalesConsolas);

    /// <summary>Ventas del módulo de PCs, llamadas «Ventas de internet» en el resumen.</summary>
    public string InternetSalesText => PcSalesText;

    /// <summary>Billar y consolas van juntos en «Ventas juegos de mesa».</summary>
    public string BoardGamesSalesText => Detail is null
        ? "—"
        : Fmt.Money(Detail.SessionSalesBillar + Detail.SessionSalesConsolas);

    /// <summary>Impresiones y otros cobros sueltos (ventas manuales).</summary>
    public string OtherServicesSalesText => Shift is null ? "—" : Fmt.Money(Shift.ManualSales);

    /// <summary>Suma de las cuatro líneas del resumen, sin Caja Inicial.</summary>
    public string SummaryTotalSalesText => Shift is null || Detail is null
        ? "—"
        : Fmt.Money(
            Detail.SessionSalesPc
            + Detail.SessionSalesBillar
            + Detail.SessionSalesConsolas
            + Shift.ManualSales
            + Shift.ProductSales);

    /// <summary>Efectivo generado por el personal durante el turno, sin Caja Inicial.</summary>
    public string CashSalesSummaryText => CashSalesText;

    public string QrSalesSummaryText => QrSalesText;

    /// <summary>Caja Inicial + efectivo del turno + ingresos − gastos − retiros. El QR no entra.</summary>
    public string TotalWithoutQrText => ExpectedCashText;

    public string CountsText => $"{Shift?.SessionCount ?? 0} sesiones · {Shift?.SaleCount ?? 0} ventas";
    public bool HasShiftSessions => ShiftSessions.Count > 0;
    public bool HasShiftActivities => ShiftActivities.Count > 0;
    public bool HasInitialProductCounts => InitialProductCounts.Count > 0;

    public string DifferenceText => Shift?.Difference is null
        ? "—"
        : Fmt.SignedMoney(Shift.Difference.Value, "+");

    public IBrush DifferenceBrush => Shift?.Difference switch
    {
        null => Palette.Muted,
        0 => Palette.Success,
        _ => Palette.Warning,
    };

    public void ApplySnapshot(CentralSnapshot snapshot)
    {
        Shift = snapshot.CurrentShift;
        _detail = snapshot.CurrentShiftDetail;
        SyncRecentShifts(snapshot.RecentShifts);

        ShiftSessions.Clear();
        foreach (var session in _detail?.Sessions ?? [])
        {
            ShiftSessions.Add(new ShiftSessionRowViewModel(session));
        }

        ShiftActivities.Clear();
        foreach (var activity in _detail?.Activities ?? [])
        {
            ShiftActivities.Add(new ShiftActivityRowViewModel(activity));
        }

        InitialProductCounts.Clear();
        foreach (var count in _detail?.InitialProductCounts ?? [])
        {
            InitialProductCounts.Add(new ProductCountRowViewModel(count));
        }

        OnPropertyChanged(string.Empty);
    }

    private void SyncRecentShifts(IReadOnlyList<ShiftSummaryView> shifts)
    {
        var incoming = shifts.ToList();
        var existing = RecentShifts.ToDictionary(x => x.ShiftId);

        for (var i = 0; i < incoming.Count; i++)
        {
            if (existing.TryGetValue(incoming[i].ShiftId, out var row))
            {
                var index = RecentShifts.IndexOf(row);
                if (index != i)
                {
                    RecentShifts.Move(index, i);
                }
            }
            else
            {
                RecentShifts.Insert(i, new ShiftRowViewModel(
                    incoming[i],
                    shift => _ = GenerateReportForShiftAsync(shift)));
            }
        }

        while (RecentShifts.Count > incoming.Count)
        {
            RecentShifts.RemoveAt(RecentShifts.Count - 1);
        }
    }

    [RelayCommand]
    private async Task OpenShiftAsync()
    {
        if (await _ui.OpenShiftAsync())
        {
            await _refresh();
        }
    }

    [RelayCommand]
    private async Task CloseShiftAsync()
    {
        if (Shift is null)
        {
            return;
        }

        if (await _ui.CloseShiftAsync(Shift))
        {
            await _refresh();
        }
    }

    /// <summary>
    /// Genera el PDF con el HISTORIAL del turno abierto y lo guarda en Descargas.
    /// No necesita impresora: se abre el archivo y se imprime cuando quiera.
    /// </summary>
    [RelayCommand(CanExecute = nameof(HasShift))]
    private Task GenerateReportAsync() => GenerateReportForShiftAsync(Shift!);

    [RelayCommand]
    private async Task GenerateReportForShiftAsync(ShiftSummaryView shift)
    {
        var detail = shift.ShiftId == Shift?.ShiftId
            ? Detail
            : null;

        try
        {
            // Los turnos cerrados también tienen historial: se pide al servidor.
            detail ??= await _services.Central.GetShiftDetailAsync(shift.ShiftId);

            var path = _reports.GenerateAndSave(shift, detail);
            await _ui.MessageAsync(
                "Historial generado",
                $"El historial del turno se guardó en Descargas:\n\n{path}\n\n" +
                "Incluye sesiones, ventas y movimientos. Ábrelo e imprínelo cuando quieras.");
        }
        catch (Exception ex)
        {
            await _ui.MessageAsync(
                "No se pudo generar el historial",
                $"Ocurrió un error al guardar el PDF:\n\n{ex.Message}");
        }
    }

    [RelayCommand]
    private Task IncomeAsync() => AddMovementAsync(CashMovementType.Income);

    [RelayCommand]
    private Task ExpenseAsync() => AddMovementAsync(CashMovementType.Expense);

    [RelayCommand]
    private Task WithdrawalAsync() => AddMovementAsync(CashMovementType.Withdrawal);

    /// <summary>Cobra un servicio suelto (impresión, fotocopias, etc.).</summary>
    [RelayCommand(CanExecute = nameof(HasShift))]
    private async Task OtherServiceAsync()
    {
        if (await _ui.RegisterOtherServiceAsync())
        {
            await _refresh();
        }
    }

    private async Task AddMovementAsync(CashMovementType type)
    {
        if (Shift is null)
        {
            await _ui.MessageAsync("Caja cerrada", "Primero abre tu turno de caja.");
            return;
        }

        if (await _ui.RegisterCashMovementAsync(type))
        {
            await _refresh();
        }
    }

    [RelayCommand]
    private Task RefreshAsync() => _refresh();
}

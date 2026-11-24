using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CyberCafe.Desktop.ViewModels;

/// <summary>
/// Una de las casillas «Vendí» de la fila. Marcarla es vender una unidad; volver a
/// tocarla pide el motivo y anula esa venta concreta.
/// </summary>
public partial class VendiCellViewModel : ObservableObject
{
    private readonly ProductEditorViewModel _row;

    public VendiCellViewModel(ProductEditorViewModel row, int index)
    {
        _row = row;
        Index = index + 1;
    }

    public int Index { get; }
    public bool IsMarked { get; private set; }
    public int? SaleId { get; private set; }
    public decimal Amount { get; private set; }

    public string Mark => IsMarked ? "X" : string.Empty;

    public IBrush Background => IsMarked
        ? Palette.Brush("#681ab6")
        : Palette.Brush("#0B1220");

    public IBrush Foreground => IsMarked
        ? Palette.Brush("#FFFFFF")
        : Palette.Brush("#475569");

    public IBrush BorderBrush => IsMarked
        ? Palette.Brush("#681ab6")
        : Palette.Brush("#1F2F47");

    public string Hint => IsMarked
        ? $"Vendí {Index}: {Fmt.Money(Amount)}. Clic para anular y escribir el motivo."
        : $"Vendí {Index}: libre. Clic para registrar una venta.";

    /// <summary>Avisa a la fila para recalcular su total al marcar o anular.</summary>
    public event Action? Changed;

    public void SetMarked(int? saleId, decimal amount)
    {
        IsMarked = true;
        SaleId = saleId;
        Amount = amount;
        RaiseChanged();
    }

    public void Clear()
    {
        IsMarked = false;
        SaleId = null;
        Amount = 0;
        RaiseChanged();
    }

    private void RaiseChanged()
    {
        OnPropertyChanged(nameof(IsMarked));
        OnPropertyChanged(nameof(SaleId));
        OnPropertyChanged(nameof(Amount));
        OnPropertyChanged(nameof(Mark));
        OnPropertyChanged(nameof(Background));
        OnPropertyChanged(nameof(Foreground));
        OnPropertyChanged(nameof(BorderBrush));
        OnPropertyChanged(nameof(Hint));
        Changed?.Invoke();
    }

    [RelayCommand]
    private void Toggle() => _row.ToggleVendiCell(this);
}

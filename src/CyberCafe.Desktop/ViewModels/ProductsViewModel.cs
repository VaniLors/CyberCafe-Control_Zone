using System.Collections.ObjectModel;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CyberCafe.Contracts;
using CyberCafe.Desktop.Services;
using CyberCafe.Domain;

namespace CyberCafe.Desktop.ViewModels;

/// <summary>
/// Tabla de productos tipo Excel: una fila por producto y 15 casillas «Vendí».
/// Cada X es una unidad vendida y se cobra al instante; destacharla pide el motivo
/// y anula esa venta concreta.
/// </summary>
public partial class ProductsViewModel : ObservableObject
{
    private readonly AppServices _services;
    private readonly Func<Task> _refresh;
    private bool _busy;

    public ProductsViewModel(AppServices services, Func<Task> refresh)
    {
        _services = services;
        _refresh = refresh;
        _services.Session.Changed += OnSessionChanged;
        Rows.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(RowCountText));
            OnPropertyChanged(nameof(GrandTotalText));
            OnPropertyChanged(nameof(TotalQuantityText));
        };
    }

    /// <summary>Filas de la tabla. Las nuevas (sin guardar) quedan al final.</summary>
    public ObservableCollection<ProductEditorViewModel> Rows { get; } = [];

    /// <summary>Encabezados repetidos «Vendí» de la tabla (crece con el botón +).</summary>
    public ObservableCollection<int> VendiColumns { get; } =
        new(Enumerable.Range(1, ProductEditorViewModel.DefaultVendiColumnCount));

    private ProductEditorViewModel AddRow(ProductView? view, int index)
    {
        var row = new ProductEditorViewModel(view, MarkCellAsync, UnmarkCellAsync, VendiColumns.Count);
        row.TotalsChanged += OnTotalsChanged;
        Rows.Insert(index, row);
        return row;
    }

    private void OnTotalsChanged()
    {
        OnPropertyChanged(nameof(GrandTotalText));
        OnPropertyChanged(nameof(TotalQuantityText));
    }

    /// <summary>Suma de los totales de todas las filas: el «Total-Ventas» final.</summary>
    public string GrandTotalText => Fmt.Money(Rows.Sum(x => x.RowTotal));

    /// <summary>Unidades vendidas en todo el turno.</summary>
    public string TotalQuantityText => Rows.Sum(x => x.Quantity).ToString();

    public bool CanManage => _services.Session.IsOwner;

    public bool HasShift => _services.Session.Shift is not null;

    public string ShiftText => HasShift
        ? $"Turno abierto · caja esperada {Fmt.Money(_services.Session.Shift!.ExpectedCash)}"
        : "Abre tu turno de caja para poder marcar ventas.";

    public string RowCountText
    {
        get
        {
            var count = Rows.Count(x => !x.IsNew);
            return count == 1 ? "1 producto" : $"{count} productos";
        }
    }

    [ObservableProperty]
    private string _feedback = string.Empty;

    [ObservableProperty]
    private bool _isError;

    public IBrush FeedbackBrush => IsError ? Palette.Danger : Palette.Success;

    public bool IsFeedbackVisible => !string.IsNullOrWhiteSpace(Feedback);

    partial void OnFeedbackChanged(string value) => OnPropertyChanged(nameof(IsFeedbackVisible));

    partial void OnIsErrorChanged(bool value) => OnPropertyChanged(nameof(FeedbackBrush));

    private void OnSessionChanged()
    {
        OnPropertyChanged(nameof(CanManage));
        OnPropertyChanged(nameof(HasShift));
        OnPropertyChanged(nameof(ShiftText));
    }

    public void ApplySnapshot(CentralSnapshot snapshot)
    {
        var incoming = snapshot.Products
            .OrderBy(x => x.Category)
            .ThenBy(x => x.Name)
            .ToList();

        var existing = Rows.Where(x => !x.IsNew).ToDictionary(x => x.Id!.Value);

        for (var i = 0; i < incoming.Count; i++)
        {
            var view = incoming[i];
            if (existing.TryGetValue(view.Id, out var row))
            {
                row.Update(view);
                var index = Rows.IndexOf(row);
                if (index != i)
                {
                    Rows.Move(index, i);
                }
            }
            else
            {
                AddRow(view, i);
            }
        }

        for (var i = Rows.Count - 1; i >= 0; i--)
        {
            var row = Rows[i];
            if (!row.IsNew && incoming.All(x => x.Id != row.Id))
            {
                row.TotalsChanged -= OnTotalsChanged;
                Rows.RemoveAt(i);
            }
        }

        OnPropertyChanged(nameof(RowCountText));
    }

    [RelayCommand]
    private void NewProduct()
    {
        if (!CanManage || _busy)
        {
            return;
        }

        AddRow(null, Rows.Count);
        Feedback = "Nueva fila lista. Escribe el detalle y el precio, y pulsa Guardar.";
        IsError = false;
        OnPropertyChanged(nameof(RowCountText));
    }

    /// <summary>El + de la cabecera agrega una casilla «Vendí» para todas las filas.</summary>
    [RelayCommand]
    private void AddVendiColumn()
    {
        var index = VendiColumns.Count;
        VendiColumns.Add(index + 1);
        foreach (var row in Rows)
        {
            row.AddVendiCell(index);
        }

        Feedback = $"Agregada la casilla «Vendí» {index + 1} a todos los productos.";
        IsError = false;
    }

    [RelayCommand]
    private void CancelNew(ProductEditorViewModel? row)
    {
        if (row is not null && row.IsNew)
        {
            row.TotalsChanged -= OnTotalsChanged;
            Rows.Remove(row);
            OnPropertyChanged(nameof(RowCountText));
        }
    }

    [RelayCommand]
    private async Task SaveProductAsync(ProductEditorViewModel? row)
    {
        if (row is null || !CanManage || _busy || _services.Session.EmployeeId is null)
        {
            return;
        }

        var request = row.Build(out var error);
        if (request is null)
        {
            Feedback = error;
            IsError = true;
            return;
        }

        _busy = true;
        try
        {
            Feedback = "Guardando producto...";
            var result = await _services.Central.UpsertProductAsync(
                request,
                _services.Session.EmployeeId.Value);

            Feedback = result.Message;
            IsError = !result.Success;
            if (!result.Success)
            {
                return;
            }

            if (row.IsNew)
            {
                Rows.Remove(row);
            }
            else
            {
                row.MarkSaved();
            }

            OnPropertyChanged(nameof(RowCountText));
            await _refresh();
        }
        finally
        {
            _busy = false;
        }
    }

    private async Task MarkCellAsync(ProductEditorViewModel row, VendiCellViewModel cell)
    {
        if (_busy || row.IsNew || cell.IsMarked || _services.Session.EmployeeId is null)
        {
            return;
        }

        _busy = true;
        try
        {
            var result = await _services.Central.SellProductsAsync(
                new ProductSaleRequest(
                    [new ProductSaleLine(row.Id!.Value, 1)],
                    PaymentMethod.Cash),
                _services.Session.EmployeeId.Value);

            if (!result.Success)
            {
                Feedback = result.Message;
                IsError = true;
                return;
            }

            cell.SetMarked(result.Id, row.UnitPrice);
            Feedback = $"{row.Name}: una unidad vendida. {result.Message}";
            IsError = false;
            await _refresh();
        }
        finally
        {
            _busy = false;
        }
    }

    private async Task UnmarkCellAsync(ProductEditorViewModel row, VendiCellViewModel cell)
    {
        if (_busy || row.IsNew || !cell.IsMarked || _services.Session.EmployeeId is null)
        {
            return;
        }

        _busy = true;
        try
        {
            var note = await _services.Ui.AskCancelSaleNoteAsync(row.Name, 1);
            if (string.IsNullOrWhiteSpace(note))
            {
                return;
            }

            var result = await _services.Central.VoidProductSaleAsync(
                new ProductVoidRequest(row.Id!.Value, 1, note, cell.SaleId),
                _services.Session.EmployeeId.Value);

            if (!result.Success)
            {
                Feedback = result.Message;
                IsError = true;
                return;
            }

            cell.Clear();
            Feedback = result.Message;
            IsError = false;
            await _refresh();
        }
        finally
        {
            _busy = false;
        }
    }
}

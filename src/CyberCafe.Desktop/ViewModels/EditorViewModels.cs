using System.Collections.ObjectModel;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CyberCafe.Contracts;
using CyberCafe.Domain;
using CyberCafe.Domain.Billing;

namespace CyberCafe.Desktop.ViewModels;

public partial class RatePlanEditorViewModel : ObservableObject
{
    public RatePlanEditorViewModel(RatePlanView view)
    {
        Id = view.Id;
        Name = view.Name;
        TypeLabel = Options.TypeLabel(view.ResourceType);
        AssignedResources = view.AssignedResources;
        PricePerHourText = Fmt.MoneyValue(view.PricePerHour);
        MinimumMinutesText = view.MinimumMinutes.ToString();
        IncrementText = view.BillingIncrementMinutes.ToString();
        GraceText = view.GraceMinutes.ToString();
        UpdatePreview();
    }

    public int Id { get; }
    public string TypeLabel { get; }
    public int AssignedResources { get; }

    [ObservableProperty]
    private string _name = string.Empty;

    [ObservableProperty]
    private string _pricePerHourText = "0.00";

    [ObservableProperty]
    private string _minimumMinutesText = "30";

    [ObservableProperty]
    private string _incrementText = "30";

    [ObservableProperty]
    private string _graceText = "0";

    [ObservableProperty]
    private string _previewText = string.Empty;

    partial void OnPricePerHourTextChanged(string value) => UpdatePreview();

    partial void OnMinimumMinutesTextChanged(string value) => UpdatePreview();

    partial void OnIncrementTextChanged(string value) => UpdatePreview();

    private void UpdatePreview()
    {
        var snapshot = new BillingSnapshot(
            Fmt.ParseMoney(PricePerHourText),
            Math.Max(1, Fmt.ParseInt(MinimumMinutesText)),
            Math.Max(1, Fmt.ParseInt(IncrementText)),
            0);

        var half = BillingCalculator.CalculateForMinutes(30, snapshot);
        var hour = BillingCalculator.CalculateForMinutes(60, snapshot);
        var ninety = BillingCalculator.CalculateForMinutes(90, snapshot);

        PreviewText =
            $"30 min = {Fmt.Money(half.Amount)} · 1 h = {Fmt.Money(hour.Amount)} · 1 h 30 = {Fmt.Money(ninety.Amount)}";
    }

    public RatePlanUpdateRequest? Build(out string error)
    {
        error = string.Empty;

        if (string.IsNullOrWhiteSpace(Name))
        {
            error = "La tarifa necesita un nombre.";
            return null;
        }

        var price = Fmt.ParseMoney(PricePerHourText);
        var minimum = Fmt.ParseInt(MinimumMinutesText);
        var increment = Fmt.ParseInt(IncrementText);
        var grace = Fmt.ParseInt(GraceText);

        if (price < 0 || minimum < 0 || increment < 1 || grace < 0)
        {
            error = "Revisa los valores: precio y mínimo no pueden ser negativos y el bloque debe ser al menos 1 minuto.";
            return null;
        }

        return new RatePlanUpdateRequest(Id, Name.Trim(), price, minimum, increment, grace);
    }
}

public partial class ResourceEditorViewModel : ObservableObject
{
    private readonly IReadOnlyList<RatePlanView> _allRates;
    private readonly ResourceType? _presetType;
    private readonly ResourceSection _section;

    public ResourceEditorViewModel(
        ResourceView? view,
        IReadOnlyList<RatePlanView> rates,
        ResourceType? presetType = null,
        string? suggestedCode = null,
        string? suggestedName = null)
    {
        _allRates = rates;
        _presetType = presetType;
        _section = view?.Section ?? ResourceSection.General;
        Id = view?.Id;

        if (view is null)
        {
            Code = suggestedCode ?? string.Empty;
            Name = suggestedName ?? string.Empty;
            IpAddress = string.Empty;
            Notes = string.Empty;
            IsActive = true;
            SelectedType = Options.ResourceTypes.FirstOrDefault(x => x.Value == (presetType ?? ResourceType.Pc))
                ?? Options.ResourceTypes[0];
            RebuildRates();
            SelectedRate = RateOptions.FirstOrDefault();
        }
        else
        {
            Code = view.Code;
            Name = view.Name;
            IpAddress = view.IpAddress ?? string.Empty;
            Notes = view.Notes ?? string.Empty;
            IsActive = view.IsActive;
            SelectedType = Options.ResourceTypes.FirstOrDefault(x => x.Value == view.Type) ?? Options.ResourceTypes[0];
            RebuildRates();
            SelectedRate = RateOptions.FirstOrDefault(x => x.Id == view.RatePlanId) ?? RateOptions.FirstOrDefault();
        }
    }

    public int? Id { get; }
    public bool IsNew => Id is null;
    public string Title => IsNew ? "Nuevo recurso" : $"{Code} · {Name}";
    public bool IsTypeLocked => _presetType is not null;

    public string TypeLabel => SelectedType?.Label ?? string.Empty;

    public string RateLabel => SelectedRate is null
        ? "Sin tarifa"
        : $"{SelectedRate.Name} · {Fmt.Money(SelectedRate.PricePerHour)}/h";

    public string StateLabel => IsActive ? "Activo" : "Inactivo";

    public IBrush StateBrush => IsActive ? Palette.Success : Palette.Warning;

    public string ToggleActiveLabel => IsActive ? "Desactivar" : "Activar";

    public string DialogTitle => !IsNew
        ? "Editar equipo"
        : _presetType switch
        {
            ResourceType.Pc => "Agregar PC",
            ResourceType.Billar => "Agregar billar",
            ResourceType.Ps5 => "Agregar consola",
            _ => "Agregar equipo",
        };

    public IReadOnlyList<TypeOption> TypeOptions => Options.ResourceTypes;
    public ObservableCollection<RatePlanView> RateOptions { get; } = [];

    [ObservableProperty]
    private string _code = string.Empty;

    [ObservableProperty]
    private string _name = string.Empty;

    [ObservableProperty]
    private string _ipAddress = string.Empty;

    [ObservableProperty]
    private string _notes = string.Empty;

    [ObservableProperty]
    private bool _isActive = true;

    [ObservableProperty]
    private TypeOption? _selectedType;

    [ObservableProperty]
    private RatePlanView? _selectedRate;

    partial void OnSelectedTypeChanged(TypeOption? value)
    {
        RebuildRates();
        SelectedRate = RateOptions.FirstOrDefault();
        OnPropertyChanged(nameof(TypeLabel));
    }

    partial void OnSelectedRateChanged(RatePlanView? value) => OnPropertyChanged(nameof(RateLabel));

    partial void OnIsActiveChanged(bool value)
    {
        OnPropertyChanged(nameof(StateLabel));
        OnPropertyChanged(nameof(StateBrush));
        OnPropertyChanged(nameof(ToggleActiveLabel));
    }

    private void RebuildRates()
    {
        var current = SelectedRate?.Id;
        RateOptions.Clear();

        foreach (var rate in _allRates.Where(x => x.ResourceType == (SelectedType?.Value ?? ResourceType.Pc)))
        {
            RateOptions.Add(rate);
        }

        if (current is not null)
        {
            SelectedRate = RateOptions.FirstOrDefault(x => x.Id == current) ?? RateOptions.FirstOrDefault();
        }
    }

    public ResourceUpsertRequest? Build(out string error)
    {
        error = string.Empty;

        if (string.IsNullOrWhiteSpace(Code) || string.IsNullOrWhiteSpace(Name))
        {
            error = "El código y el nombre son obligatorios.";
            return null;
        }

        if (SelectedType is null || SelectedRate is null)
        {
            error = "Selecciona el tipo y una tarifa.";
            return null;
        }

        return new ResourceUpsertRequest(
            Id,
            Code.Trim(),
            Name.Trim(),
            SelectedType.Value,
            _section,
            string.IsNullOrWhiteSpace(IpAddress) ? null : IpAddress.Trim(),
            SelectedRate.Id,
            IsActive,
            string.IsNullOrWhiteSpace(Notes) ? null : Notes.Trim());
    }
}

public partial class ProductEditorViewModel : ObservableObject
{
    private readonly Func<ProductEditorViewModel, VendiCellViewModel, Task>? _markCell;
    private readonly Func<ProductEditorViewModel, VendiCellViewModel, Task>? _unmarkCell;
    private bool _suppressDirty;
    private decimal _unitPrice;
    private decimal _rowTotal;
    private int _quantity;
    private int _stock = -1; // -1 = sin límite de unidades
    private int _defaultVendiColumnCount;

    public ProductEditorViewModel(
        ProductView? view,
        Func<ProductEditorViewModel, VendiCellViewModel, Task>? markCell = null,
        Func<ProductEditorViewModel, VendiCellViewModel, Task>? unmarkCell = null,
        int vendiColumnCount = DefaultVendiColumnCount)
    {
        _markCell = markCell;
        _unmarkCell = unmarkCell;
        _defaultVendiColumnCount = vendiColumnCount;
        Id = view?.Id;
        _unitPrice = view?.Price ?? 0;
        _stock = view?.Stock ?? -1;

        if (view is null)
        {
            Name = string.Empty;
            PriceText = "0.00";
            StockText = string.Empty;
            ImageSource = string.Empty;
            IsActive = true;
            SelectedCategory = Options.Categories[0];
        }
        else
        {
            Name = view.Name;
            PriceText = Fmt.MoneyValue(view.Price);
            StockText = view.Stock?.ToString() ?? string.Empty;
            ImageSource = view.ImageSource ?? string.Empty;
            IsActive = view.IsActive;
            SelectedCategory = Options.Categories.FirstOrDefault(x => x.Value == view.Category)
                ?? Options.Categories[0];
        }

        VendiCells = [];
        var salesInShift = view?.SalesInShift?.Count ?? 0;
        var boxCount = view?.Stock is int stock
            ? Math.Max(stock + salesInShift, salesInShift)
            : Math.Max(vendiColumnCount, salesInShift);
        for (var i = 0; i < boxCount; i++)
        {
            AddVendiCell(i);
        }

        ApplySales(view);
        RecalculateTotal();
    }

    /// <summary>Cantidad inicial de casillas «Vendí» por fila.</summary>
    public const int DefaultVendiColumnCount = 15;

    /// <summary>Observable para que el botón + pueda agregar columnas en caliente.</summary>
    public ObservableCollection<VendiCellViewModel> VendiCells { get; }

    /// <summary>Avisa a la tabla para recalcular el total general.</summary>
    public event Action? TotalsChanged;

    /// <summary>Precio unitario vigente, usado al marcar una casilla nueva.</summary>
    public decimal UnitPrice => _unitPrice;

    /// <summary>Suma de las X marcadas en esta fila.</summary>
    public decimal RowTotal => _rowTotal;

    public string RowTotalText => Fmt.Money(RowTotal);

    /// <summary>Unidades vendidas en esta fila (cantidad de X marcadas).</summary>
    public int Quantity => VendiCells.Count(x => x.IsMarked);

    public string QuantityText => Quantity.ToString();

    /// <summary>El producto tiene un número de unidades definido por el dueño.</summary>
    public bool HasDefinedStock => _stock >= 0;

    /// <summary>Se vendieron todas las unidades disponibles.</summary>
    public bool IsSoldOut => HasDefinedStock && _stock <= 0;

    /// <summary>Aviso que se muestra al lado del producto cuando ya no quedan unidades.</summary>
    public string SoldOutText => IsSoldOut ? $"Agotado: {Name}" : string.Empty;

    /// <summary>Cuántas casillas «Vendí» tiene esta fila (una por unidad anotada).</summary>
    public int BoxCount => VendiCells.Count;

    /// <summary>Agrega una casilla al final de la fila.</summary>
    public void AddVendiCell(int index)
    {
        var cell = new VendiCellViewModel(this, index);
        cell.Changed += OnCellChanged;
        VendiCells.Insert(index, cell);
    }

    /// <summary>Ajusta las casillas a las unidades anotadas, sin borrar ventas vivas.</summary>
    private void SyncVendiCells(int target)
    {
        while (VendiCells.Count > target && !VendiCells[^1].IsMarked)
        {
            var cell = VendiCells[^1];
            cell.Changed -= OnCellChanged;
            VendiCells.RemoveAt(VendiCells.Count - 1);
        }

        while (VendiCells.Count < target)
        {
            AddVendiCell(VendiCells.Count);
        }
    }

    private void OnCellChanged()
    {
        RecalculateTotal();
        TotalsChanged?.Invoke();
    }

    private void RecalculateTotal()
    {
        var total = VendiCells.Where(x => x.IsMarked).Sum(x => x.Amount);
        var quantity = Quantity;
        if (total == _rowTotal && quantity == _quantity)
        {
            return;
        }

        _rowTotal = total;
        _quantity = quantity;
        OnPropertyChanged(nameof(RowTotal));
        OnPropertyChanged(nameof(RowTotalText));
        OnPropertyChanged(nameof(Quantity));
        OnPropertyChanged(nameof(QuantityText));
    }

    /// <summary>Un turno pulsa una casilla: vende una unidad, o anula esa venta.</summary>
    internal void ToggleVendiCell(VendiCellViewModel cell)
    {
        if (IsNew)
        {
            return;
        }

        if (cell.IsMarked)
        {
            if (_unmarkCell is not null)
            {
                _ = _unmarkCell(this, cell);
            }
        }
        else if (_markCell is not null)
        {
            _ = _markCell(this, cell);
        }
    }

    /// <summary>Coloca las X según las ventas vivas del turno, conservando su posición.</summary>
    private void ApplySales(ProductView? view)
    {
        var sales = view?.SalesInShift ?? [];
        var knownIds = sales.Select(x => x.SaleId).ToHashSet();

        foreach (var cell in VendiCells)
        {
            if (cell.IsMarked && (!cell.SaleId.HasValue || !knownIds.Contains(cell.SaleId.Value)))
            {
                cell.Clear();
            }
        }

        foreach (var sale in sales)
        {
            var marked = VendiCells.FirstOrDefault(x => x.IsMarked && x.SaleId == sale.SaleId);
            if (marked is not null)
            {
                if (marked.Amount != sale.Amount)
                {
                    marked.SetMarked(sale.SaleId, sale.Amount);
                }

                continue;
            }

            var free = VendiCells.FirstOrDefault(x => !x.IsMarked);
            if (free is null)
            {
                break;
            }

            free.SetMarked(sale.SaleId, sale.Amount);
        }
    }

    /// <summary>Actualiza la fila con el snapshot sin sobrescribir lo que se está editando.</summary>
    public void Update(ProductView view)
    {
        if (!IsDirty)
        {
            _suppressDirty = true;
            Name = view.Name;
            PriceText = Fmt.MoneyValue(view.Price);
            StockText = view.Stock?.ToString() ?? string.Empty;
            ImageSource = view.ImageSource ?? string.Empty;
            IsActive = view.IsActive;
            SelectedCategory = Options.Categories.FirstOrDefault(x => x.Value == view.Category)
                ?? Options.Categories[0];
            _unitPrice = view.Price;
            OnPropertyChanged(nameof(UnitPrice));
            _suppressDirty = false;
            IsDirty = false;
        }

        _stock = view.Stock ?? -1;
        var salesInShift = view.SalesInShift?.Count ?? 0;
        var boxCount = view.Stock is int stock
            ? Math.Max(stock + salesInShift, salesInShift)
            : Math.Max(_defaultVendiColumnCount, salesInShift);
        SyncVendiCells(boxCount);

        OnPropertyChanged(nameof(HasDefinedStock));
        OnPropertyChanged(nameof(IsSoldOut));
        OnPropertyChanged(nameof(SoldOutText));
        OnPropertyChanged(nameof(BoxCount));

        ApplySales(view);
        RecalculateTotal();
    }

    public void MarkSaved() => IsDirty = false;

    public bool IsDirty { get; private set; }

    private void MarkDirty()
    {
        if (!_suppressDirty)
        {
            IsDirty = true;
        }
    }

    public int? Id { get; }
    public bool IsNew => Id is null;
    public string Title => IsNew ? "Nuevo producto" : Name;

    public IReadOnlyList<CategoryOption> CategoryOptions => Options.Categories;

    [ObservableProperty]
    private string _name = string.Empty;

    [ObservableProperty]
    private string _priceText = "0.00";

    [ObservableProperty]
    private string _stockText = string.Empty;

    [ObservableProperty]
    private bool _isActive = true;

    [ObservableProperty]
    private string _imageSource = string.Empty;

    [ObservableProperty]
    private CategoryOption? _selectedCategory;

    [ObservableProperty]
    private bool _isExpanded;

    public bool IsAlcohol => SelectedCategory?.Value == ProductCategory.Alcohol;

    [RelayCommand]
    private void ToggleDetails() => IsExpanded = !IsExpanded;

    partial void OnSelectedCategoryChanged(CategoryOption? value)
    {
        OnPropertyChanged(nameof(IsAlcohol));
        MarkDirty();
    }

    partial void OnImageSourceChanged(string value) => MarkDirty();

    partial void OnNameChanged(string value)
    {
        MarkDirty();
        OnPropertyChanged(nameof(SoldOutText));
    }

    partial void OnPriceTextChanged(string value)
    {
        MarkDirty();
        var price = Fmt.ParseMoney(value);
        if (price >= 0 && price != _unitPrice)
        {
            _unitPrice = price;
            OnPropertyChanged(nameof(UnitPrice));
        }
    }

    partial void OnStockTextChanged(string value) => MarkDirty();

    partial void OnIsActiveChanged(bool value) => MarkDirty();

    public ProductUpsertRequest? Build(out string error)
    {
        error = string.Empty;

        if (string.IsNullOrWhiteSpace(Name))
        {
            error = "El producto necesita un nombre.";
            return null;
        }

        var price = Fmt.ParseMoney(PriceText);
        if (price < 0)
        {
            error = "El precio no puede ser negativo.";
            return null;
        }

        int? stock;
        if (string.IsNullOrWhiteSpace(StockText))
        {
            stock = null;
        }
        else
        {
            stock = Fmt.ParseInt(StockText);
            if (stock < 0)
            {
                error = "El stock no puede ser negativo.";
                return null;
            }
        }

        return new ProductUpsertRequest(
            Id,
            Name.Trim(),
            SelectedCategory?.Value ?? ProductCategory.Other,
            price,
            stock,
            IsActive,
            string.IsNullOrWhiteSpace(ImageSource) ? null : ImageSource.Trim());
    }
}

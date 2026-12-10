using System.ComponentModel;
using System.Globalization;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using CyberCafe.Contracts;
using CyberCafe.Desktop.Services;
using CyberCafe.Desktop.ViewModels;

namespace CyberCafe.Desktop.Views;

public partial class OpenShiftWindow : Window
{
    private readonly AppServices? _services;
    private readonly bool _isOwner;
    private readonly List<ProductCountRow> _productRows = [];

    public OpenShiftWindow()
    {
        InitializeComponent();
    }

    public OpenShiftWindow(AppServices services, string employeeName)
        : this(services, employeeName, true, [])
    {
    }

    public OpenShiftWindow(
        AppServices services,
        string employeeName,
        bool isOwner,
        IReadOnlyList<ProductView> products) : this()
    {
        _services = services;
        _isOwner = isOwner;

        this.FindControl<TextBlock>("EmployeeText")!.Text = isOwner
            ? $"Perfil: {employeeName}. El turno quedará registrado a tu nombre."
            : $"Perfil: {employeeName}. Anota la Caja Inicial y corrige las cantidades de los productos que te dejaron.";

        foreach (var product in products.Where(x => x.IsActive))
        {
            _productRows.Add(new ProductCountRow(product.Id, product.Name, product.Stock));
        }

        this.FindControl<ItemsControl>("ProductCountsList")!.ItemsSource = _productRows;
        this.FindControl<StackPanel>("ProductSection")!.IsVisible = !isOwner;
        this.FindControl<Button>("OpenButton")!.Content = isOwner ? "Abrir turno" : "Continuar";
    }

    /// <summary>Fila de solo conteo: el nombre no se puede cambiar, la cantidad sí.</summary>
    private sealed class ProductCountRow(int productId, string name, int? stock)
        : INotifyPropertyChanged
    {
        // Si el producto no controla inventario (stock nulo), la casilla empieza
        // vacía para no convertirlo en «agotado» sin querer.
        private readonly int? _originalStock = stock;
        private string _quantityText =
            stock is null ? string.Empty : stock.Value.ToString(CultureInfo.InvariantCulture);

        public int ProductId { get; } = productId;
        public string Name { get; } = name;

        public string QuantityText
        {
            get => _quantityText;
            set
            {
                if (_quantityText == value)
                {
                    return;
                }

                _quantityText = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(QuantityText)));
            }
        }

        /// <summary>
        /// Indica si hay que llevar esta cantidad al stock real. Se envía lo que el
        /// empleado cambió, además de los productos que ya tenían cantidad.
        /// </summary>
        public bool ShouldApplyStock
        {
            get
            {
                var text = _quantityText?.Trim() ?? string.Empty;

                // Vaciar una cantidad que existía significa dejarla en 0.
                if (text.Length == 0)
                {
                    return _originalStock is not null;
                }

                if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value))
                {
                    return false;
                }

                // Un producto sin inventario empieza vacío; cualquier número escrito
                // (incluido 0) activa el control de cantidad.
                return _originalStock is null || value != _originalStock.Value;
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    private void OnQuantityFocus(object? sender, FocusChangedEventArgs e)
    {
        if (sender is TextBox box)
        {
            box.SelectAll();
        }
    }

    /// <summary>
    /// Respaldo del enlace: guarda lo escrito aunque el TextBox no haya perdido el foco
    /// antes de pulsar «Continuar».
    /// </summary>
    private void OnQuantityTextChanged(object? sender, TextChangedEventArgs e)
    {
        if (sender is TextBox { DataContext: ProductCountRow row } box)
        {
            row.QuantityText = box.Text ?? string.Empty;
        }
    }

    private void OnQuantityDown(object? sender, RoutedEventArgs e) => AdjustQuantity(sender, -1);

    private void OnQuantityUp(object? sender, RoutedEventArgs e) => AdjustQuantity(sender, 1);

    private static void AdjustQuantity(object? sender, int delta)
    {
        if (sender is not Button { DataContext: ProductCountRow row })
        {
            return;
        }

        var text = row.QuantityText?.Trim() ?? string.Empty;
        var current = int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value)
            ? value
            : 0;

        var updated = Math.Max(0, current + delta);
        row.QuantityText = updated.ToString(CultureInfo.InvariantCulture);
    }

    private void OnQuickCash(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: not null } button)
        {
            this.FindControl<TextBox>("CashBox")!.Text = button.Tag.ToString();
        }
    }

    private async void OnOpen(object? sender, RoutedEventArgs e)
    {
        if (_services?.Session.EmployeeId is not int employeeId)
        {
            return;
        }

        var amount = Fmt.ParseMoney(this.FindControl<TextBox>("CashBox")!.Text);
        if (amount < 0)
        {
            ShowError("La Caja Inicial no puede ser negativa.");
            return;
        }

        List<ProductCountLine>? counts = null;
        if (!_isOwner)
        {
            counts = [];
            foreach (var row in _productRows)
            {
                var text = row.QuantityText?.Trim() ?? string.Empty;

                // Una casilla vacía cuenta como 0 para no obligar a escribir el cero.
                var quantity = 0;
                if (text.Length > 0
                    && (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out quantity)
                        || quantity < 0))
                {
                    ShowError($"La cantidad de «{row.Name}» debe ser un número entero de 0 o más.");
                    return;
                }

                // Se envía lo contado y también los cambios a 0, para que la
                // Cantidad del producto quede igual a lo que anotó el empleado.
                if (quantity > 0 || row.ShouldApplyStock)
                {
                    counts.Add(new ProductCountLine(row.ProductId, quantity));
                }
            }
        }

        var button = this.FindControl<Button>("OpenButton")!;
        button.IsEnabled = false;

        try
        {
            var result = await _services.Central.OpenShiftAsync(
                new OpenShiftRequest(employeeId, amount, counts));

            if (!result.Success)
            {
                ShowError(result.Message);
                return;
            }

            Close(true);
        }
        catch (Exception ex)
        {
            ShowError($"No se pudo abrir el turno: {ex.Message}");
        }
        finally
        {
            button.IsEnabled = true;
        }
    }

    private void OnCancel(object? sender, RoutedEventArgs e) => Close(false);

    private void ShowError(string message)
    {
        var label = this.FindControl<TextBlock>("ErrorText")!;
        label.Text = message;
        label.IsVisible = true;
    }
}

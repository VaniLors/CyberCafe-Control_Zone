using Avalonia.Controls;
using Avalonia.Interactivity;
using CyberCafe.Desktop.Services;
using CyberCafe.Desktop.ViewModels;
using CyberCafe.Domain;

namespace CyberCafe.Desktop.Views;

public partial class CashMovementWindow : Window
{
    private readonly AppServices? _services;
    private readonly CashMovementType _type;

    public CashMovementWindow()
    {
        InitializeComponent();
    }

    public CashMovementWindow(AppServices services, CashMovementType type) : this()
    {
        _services = services;
        _type = type;

        var (title, hint, defaultDescription) = type switch
        {
            CashMovementType.Income => (
                "Ingreso de caja",
                "Dinero que entra a la caja además de las ventas (por ejemplo, cambio del dueño).",
                "Ingreso de efectivo"),
            CashMovementType.Expense => (
                "Gasto pagado de caja",
                "Dinero que sale de la caja para pagar algo (proveedor, internet, limpieza).",
                "Gasto"),
            _ => (
                "Retiro de caja",
                "Dinero que el dueño retira de la caja. No cuenta como venta.",
                "Retiro"),
        };

        Title = title;
        this.FindControl<TextBlock>("TitleText")!.Text = title;
        this.FindControl<TextBlock>("HintText")!.Text = hint;
        this.FindControl<TextBox>("DescriptionBox")!.Text = defaultDescription;
        this.FindControl<Button>("SaveButton")!.Content = "Registrar";
    }

    private async void OnSave(object? sender, RoutedEventArgs e)
    {
        if (_services?.Session.EmployeeId is not int employeeId)
        {
            return;
        }

        var amount = Fmt.ParseMoney(this.FindControl<TextBox>("AmountBox")!.Text);
        if (amount <= 0)
        {
            ShowError("El monto debe ser mayor a cero.");
            return;
        }

        var description = this.FindControl<TextBox>("DescriptionBox")!.Text;
        if (string.IsNullOrWhiteSpace(description))
        {
            ShowError("Escribe una descripción para el movimiento.");
            return;
        }

        var button = this.FindControl<Button>("SaveButton")!;
        button.IsEnabled = false;

        try
        {
            var result = await _services.Central.AddCashMovementAsync(
                employeeId,
                _type,
                amount,
                description.Trim());

            if (!result.Success)
            {
                ShowError(result.Message);
                return;
            }

            Close(true);
        }
        catch (Exception ex)
        {
            ShowError($"No se pudo registrar el movimiento: {ex.Message}");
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

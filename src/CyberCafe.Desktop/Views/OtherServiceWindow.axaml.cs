using Avalonia.Controls;
using Avalonia.Interactivity;
using CyberCafe.Contracts;
using CyberCafe.Desktop.Services;
using CyberCafe.Desktop.ViewModels;
using CyberCafe.Domain;

namespace CyberCafe.Desktop.Views;

public partial class OtherServiceWindow : Window
{
    private readonly AppServices? _services;

    public OtherServiceWindow()
    {
        InitializeComponent();
    }

    public OtherServiceWindow(AppServices services) : this()
    {
        _services = services;
    }

    private async void OnSave(object? sender, RoutedEventArgs e)
    {
        if (_services?.Session.EmployeeId is not int employeeId)
        {
            return;
        }

        var concept = this.FindControl<TextBox>("ConceptBox")!.Text?.Trim() ?? string.Empty;
        if (concept.Length == 0)
        {
            ShowError("Escribe el concepto del servicio (por ejemplo, «Impresión»).");
            return;
        }

        var amount = Fmt.ParseMoney(this.FindControl<TextBox>("AmountBox")!.Text);
        if (amount <= 0)
        {
            ShowError("El monto debe ser mayor a cero.");
            return;
        }

        var method = this.FindControl<ComboBox>("PaymentBox")!.SelectedIndex == 1
            ? PaymentMethod.Qr
            : PaymentMethod.Cash;

        var button = this.FindControl<Button>("SaveButton")!;
        button.IsEnabled = false;

        try
        {
            var result = await _services.Central.AddOtherServiceSaleAsync(
                new OtherServiceSaleRequest(concept, amount, method),
                employeeId);

            if (!result.Success)
            {
                ShowError(result.Message);
                return;
            }

            Close(true);
        }
        catch (Exception ex)
        {
            ShowError($"No se pudo registrar el servicio: {ex.Message}");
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

using Avalonia.Controls;
using Avalonia.Interactivity;
using CyberCafe.Contracts;
using CyberCafe.Data;
using CyberCafe.Desktop.Services;
using CyberCafe.Desktop.ViewModels;

namespace CyberCafe.Desktop.Views;

public partial class CloseShiftWindow : Window
{
    private readonly AppServices? _services;
    private readonly ShiftSummaryView? _shift;

    public CloseShiftWindow()
    {
        InitializeComponent();
    }

    public CloseShiftWindow(AppServices services, ShiftSummaryView shift) : this()
    {
        _services = services;
        _shift = shift;

        this.FindControl<TextBlock>("HeaderText")!.Text =
            $"{shift.EmployeeName} · abierto {Fmt.Date(shift.OpenedAt)}";
        this.FindControl<TextBlock>("OpeningText")!.Text = Fmt.Money(shift.OpeningCash);
        this.FindControl<TextBlock>("SessionText")!.Text = Fmt.Money(shift.SessionSales);
        this.FindControl<TextBlock>("ProductText")!.Text = Fmt.Money(shift.ProductSales);
        this.FindControl<TextBlock>("QrText")!.Text = Fmt.Money(shift.QrSales);
        this.FindControl<TextBlock>("TotalText")!.Text = Fmt.Money(shift.TotalSales);
        this.FindControl<TextBlock>("ExpectedText")!.Text = Fmt.Money(shift.ExpectedCash);
        this.FindControl<TextBox>("CountedBox")!.Text = Fmt.MoneyValue(shift.ExpectedCash);

        UpdateDifference();
    }

    private void OnCountedChanged(object? sender, TextChangedEventArgs e) => UpdateDifference();

    private void UpdateDifference()
    {
        if (_shift is null)
        {
            return;
        }

        var label = this.FindControl<TextBlock>("DifferenceText")!;
        if (string.IsNullOrWhiteSpace(this.FindControl<TextBox>("CountedBox")!.Text))
        {
            label.Text = "Escribe el efectivo contado para ver la diferencia.";
            label.Foreground = Palette.Muted;
            return;
        }

        var counted = Fmt.ParseMoney(this.FindControl<TextBox>("CountedBox")!.Text);
        var difference = Math.Round(counted - _shift.ExpectedCash, 2, MidpointRounding.AwayFromZero);

        label.Text = difference switch
        {
            0 => "Cuadra perfecto.",
            > 0 => $"Sobran {Fmt.Money(difference)}.",
            _ => $"Faltan {Fmt.Money(Math.Abs(difference))}.",
        };

        label.Foreground = difference switch
        {
            0 => Palette.Success,
            _ => Palette.Warning,
        };
    }

    private async void OnClose(object? sender, RoutedEventArgs e)
    {
        if (_services?.Session.EmployeeId is not int employeeId || _shift is null)
        {
            return;
        }

        var counted = Fmt.ParseMoney(this.FindControl<TextBox>("CountedBox")!.Text);
        if (counted < 0)
        {
            ShowError("El efectivo contado no puede ser negativo.");
            return;
        }

        var button = this.FindControl<Button>("CloseButton")!;
        button.IsEnabled = false;

        try
        {
            var result = await _services.Central.CloseShiftAsync(
                new CloseShiftRequest(
                    _shift.ShiftId,
                    counted,
                    this.FindControl<TextBox>("NotesBox")!.Text),
                employeeId);

            if (!result.Success)
            {
                ShowError(result.Message);
                return;
            }

            var dialog = new MessageDialog("Turno cerrado", result.Message);
            await dialog.ShowDialog(this);
            Close(true);
        }
        catch (Exception ex)
        {
            ShowError(DatabaseDiagnostics.FriendlyWriteError(ex, action: "el cierre del turno"));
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

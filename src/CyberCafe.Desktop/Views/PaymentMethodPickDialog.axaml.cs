using Avalonia.Controls;
using Avalonia.Interactivity;
using CyberCafe.Domain;

namespace CyberCafe.Desktop.Views;

public partial class PaymentMethodPickDialog : Window
{
    public PaymentMethodPickDialog()
    {
        InitializeComponent();
    }

    public PaymentMethodPickDialog(string title, string message) : this()
    {
        Title = title;
        this.FindControl<TextBlock>("TitleText")!.Text = title;
        this.FindControl<TextBlock>("MessageText")!.Text = message;
    }

    private void OnCash(object? sender, RoutedEventArgs e) => Close(PaymentMethod.Cash);

    private void OnQr(object? sender, RoutedEventArgs e) => Close(PaymentMethod.Qr);

    private void OnCancel(object? sender, RoutedEventArgs e) => Close(null);
}

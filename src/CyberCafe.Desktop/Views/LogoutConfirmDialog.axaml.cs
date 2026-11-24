using Avalonia.Controls;
using Avalonia.Interactivity;

namespace CyberCafe.Desktop.Views;

public partial class LogoutConfirmDialog : Window
{
    public LogoutConfirmDialog()
    {
        InitializeComponent();
    }

    private void OnNo(object? sender, RoutedEventArgs e) => Close(false);

    private void OnYes(object? sender, RoutedEventArgs e) => Close(true);
}

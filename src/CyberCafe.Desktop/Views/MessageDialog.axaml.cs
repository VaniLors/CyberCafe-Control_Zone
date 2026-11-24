using Avalonia.Controls;
using Avalonia.Interactivity;

namespace CyberCafe.Desktop.Views;

public partial class MessageDialog : Window
{
    public MessageDialog()
    {
        InitializeComponent();
    }

    public MessageDialog(string title, string message) : this()
    {
        Title = title;
        this.FindControl<TextBlock>("TitleText")!.Text = title;
        this.FindControl<TextBlock>("MessageText")!.Text = message;
    }

    private void OnOk(object? sender, RoutedEventArgs e) => Close(true);
}

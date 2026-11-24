using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace CyberCafe.Agent.Views;

public partial class PasswordPromptWindow : Window
{
    public PasswordPromptWindow()
    {
        InitializeComponent();
        Opened += (_, _) => this.FindControl<TextBox>("PasswordBox")!.Focus();
    }

    public PasswordPromptWindow(string title, string message, string confirmText = "Autorizar")
        : this()
    {
        Title = title;
        this.FindControl<TextBlock>("TitleText")!.Text = title;
        this.FindControl<TextBlock>("MessageText")!.Text = message;
        this.FindControl<Button>("OkButton")!.Content = confirmText;
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            Submit();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            Close(null);
            e.Handled = true;
        }
    }

    private void OnOk(object? sender, RoutedEventArgs e) => Submit();

    private void Submit()
    {
        var password = this.FindControl<TextBox>("PasswordBox")!.Text;
        if (string.IsNullOrWhiteSpace(password))
        {
            var error = this.FindControl<TextBlock>("ErrorText")!;
            error.Text = "Escribe la clave.";
            error.IsVisible = true;
            return;
        }

        Close(password);
    }

    private void OnCancel(object? sender, RoutedEventArgs e) => Close(null);
}

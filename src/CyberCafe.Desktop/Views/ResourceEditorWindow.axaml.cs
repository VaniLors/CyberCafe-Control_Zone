using Avalonia.Controls;
using Avalonia.Interactivity;
using CyberCafe.Contracts;
using CyberCafe.Desktop.ViewModels;

namespace CyberCafe.Desktop.Views;

public partial class ResourceEditorWindow : Window
{
    public ResourceEditorWindow()
    {
        InitializeComponent();
    }

    public ResourceEditorWindow(ResourceEditorViewModel editor) : this()
    {
        DataContext = editor;
        Title = editor.DialogTitle;

        this.FindControl<TextBlock>("TitleText")!.Text = editor.DialogTitle;
    }

    private void OnSave(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not ResourceEditorViewModel editor)
        {
            return;
        }

        var request = editor.Build(out var error);
        if (request is null)
        {
            var errorText = this.FindControl<TextBlock>("ErrorText")!;
            errorText.Text = error;
            errorText.IsVisible = true;
            return;
        }

        Close(request);
    }

    private void OnCancel(object? sender, RoutedEventArgs e) => Close((ResourceUpsertRequest?)null);
}

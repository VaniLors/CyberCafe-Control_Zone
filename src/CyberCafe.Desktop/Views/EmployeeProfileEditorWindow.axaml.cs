using Avalonia.Controls;
using Avalonia.Interactivity;
using CyberCafe.Desktop.ViewModels;

namespace CyberCafe.Desktop.Views;

/// <summary>
/// Devuelve los datos editados al cerrar con Guardar, o null al cancelar.
/// </summary>
public partial class EmployeeProfileEditorWindow : Window
{
    public EmployeeProfileEditorWindow()
    {
        InitializeComponent();
    }

    public EmployeeProfileEditorWindow(EmployeeProfileEditorViewModel viewModel) : this()
    {
        DataContext = viewModel;
    }

    private void OnSave(object? sender, RoutedEventArgs e)
        => Close(((EmployeeProfileEditorViewModel)DataContext!).BuildRequest());

    private void OnCancel(object? sender, RoutedEventArgs e) => Close(null);
}

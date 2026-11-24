using Avalonia.Controls;
using Avalonia.Interactivity;

namespace CyberCafe.Desktop.Views;

/// <summary>
/// Confirmación específica para borrar perfiles creados por error.
/// Devuelve true solo si el dueño pulsa «Sí, eliminar».
/// </summary>
public partial class DeleteProfileConfirmDialog : Window
{
    public DeleteProfileConfirmDialog()
    {
        InitializeComponent();
    }

    public DeleteProfileConfirmDialog(string employeeName) : this()
    {
        this.FindControl<TextBlock>("MessageText")!.Text =
            $"Vas a eliminar definitivamente el perfil «{employeeName}» junto con sus turnos, ventas y movimientos de caja. " +
            "Sirve para corregir perfiles escritos por error.";
    }

    private void OnConfirm(object? sender, RoutedEventArgs e) => Close(true);

    private void OnCancel(object? sender, RoutedEventArgs e) => Close(false);
}

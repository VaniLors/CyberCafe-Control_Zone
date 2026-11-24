using Avalonia.Controls;
using Avalonia.Interactivity;

namespace CyberCafe.Desktop.Views;

public partial class CancelSaleNoteDialog : Window
{
    public CancelSaleNoteDialog()
    {
        InitializeComponent();
    }

    public CancelSaleNoteDialog(string productName, int quantity) : this()
    {
        Title = "Anular venta";
        this.FindControl<TextBlock>("TitleText")!.Text = "¿Anular esta venta?";
        this.FindControl<TextBlock>("MessageText")!.Text =
            $"Vas a quitar {quantity} unidad(es) de «{productName}» de la caja del turno. " +
            "Escribe el motivo para que quede registrado en el historial.";
    }

    private void OnConfirm(object? sender, RoutedEventArgs e)
    {
        var note = this.FindControl<TextBox>("NoteBox")!.Text;
        if (string.IsNullOrWhiteSpace(note))
        {
            var error = this.FindControl<TextBlock>("ErrorText")!;
            error.Text = "Escribe el motivo; por ejemplo: «estaba vencido».";
            error.IsVisible = true;
            return;
        }

        Close(note.Trim());
    }

    private void OnCancel(object? sender, RoutedEventArgs e) => Close(null);
}

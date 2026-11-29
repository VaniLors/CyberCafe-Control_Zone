using Avalonia.Controls;
using CyberCafe.Desktop.ViewModels;

namespace CyberCafe.Desktop.Views;

public partial class MoveSessionWindow : Window
{
    public MoveSessionWindow()
    {
        InitializeComponent();
    }

    public MoveSessionWindow(MoveSessionViewModel viewModel) : this()
    {
        DataContext = viewModel;
        Title = viewModel.Title;
        viewModel.CloseRequested += result => Close(result);
    }
}

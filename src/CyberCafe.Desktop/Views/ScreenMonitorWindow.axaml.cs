using Avalonia.Controls;
using Avalonia.Threading;
using CyberCafe.Desktop.ViewModels;

namespace CyberCafe.Desktop.Views;

public partial class ScreenMonitorWindow : Window
{
    private readonly DispatcherTimer _timer;

    public ScreenMonitorWindow()
    {
        InitializeComponent();

        _timer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(1),
        };
        _timer.Tick += (_, _) => RefreshFrame();
        Closing += (_, _) => _timer.Stop();
    }

    public ScreenMonitorWindow(ScreenMonitorViewModel viewModel) : this()
    {
        DataContext = viewModel;
        Title = viewModel.Title;
        viewModel.CloseRequested += result => Close(result);
        viewModel.Refresh();
        _timer.Start();
    }

    private void RefreshFrame()
    {
        if (DataContext is ScreenMonitorViewModel viewModel)
        {
            viewModel.Refresh();
        }
    }
}

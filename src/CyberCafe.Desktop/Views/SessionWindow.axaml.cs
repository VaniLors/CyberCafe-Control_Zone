using Avalonia.Controls;
using Avalonia.Threading;
using CyberCafe.Desktop.ViewModels;

namespace CyberCafe.Desktop.Views;

public partial class SessionWindow : Window
{
    private readonly DispatcherTimer? _timer;
    private SessionViewModel? _viewModel;

    public SessionWindow()
    {
        InitializeComponent();

        _timer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(1),
        };
        _timer.Tick += (_, _) => _viewModel?.Tick();

        Opened += (_, _) =>
        {
            _viewModel = DataContext as SessionViewModel;
            _viewModel?.Tick();
            _timer?.Start();
        };

        Closed += (_, _) => _timer?.Stop();
    }
}

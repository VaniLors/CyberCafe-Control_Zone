using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using CyberCafe.Contracts;
using CyberCafe.Desktop.Services;
using CyberCafe.Desktop.ViewModels;

namespace CyberCafe.Desktop.Views;

public partial class LoginWindow : Window
{
    private readonly AppServices _services;
    private readonly LoginViewModel _viewModel;

    // Necesario para que el cargador XAML de Avalonia (diseñador y pruebas visuales)
    // pueda construir la ventana sin argumentos.
    public LoginWindow()
        : this(new AppServices())
    {
    }

    public LoginWindow(AppServices services)
    {
        _services = services;
        InitializeComponent();

        _viewModel = new LoginViewModel(services);
        DataContext = _viewModel;
        _viewModel.LoginSucceeded += OnLoginSucceeded;
        App.AttachHideToTray(this);

        Opened += async (_, _) =>
        {
            _services.Ui.Owner = this;
            await _viewModel.InitializeAsync();
        };

        Closed += (_, _) => _viewModel.LoginSucceeded -= OnLoginSucceeded;
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || _viewModel.IsBusy)
        {
            return;
        }

        if (_viewModel.LoginCommand.CanExecute(null))
        {
            _viewModel.LoginCommand.Execute(null);
        }

        e.Handled = true;
    }

    private async void OnLoginSucceeded(LoginResult result)
    {
        if (result.Employee is null)
        {
            return;
        }

        _services.Session.Set(result.Employee, result.ActiveShift);

        if (result.MustOpenShift)
        {
            _services.Ui.Owner = this;
            var opened = await _services.Ui.OpenShiftAsync();
            if (!opened)
            {
                _services.Session.Clear();
                _viewModel.Message = "Debes abrir un turno de caja para comenzar.";
                _viewModel.HasError = true;
                return;
            }

            var snapshot = await _services.Central.GetSnapshotAsync(result.Employee.Id);
            _services.Session.UpdateShift(snapshot.CurrentShift);
        }

        var main = new MainWindow(_services);

        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = main;
            main.ShowInTaskbar = true;
            main.Show();
            _services.AllowWindowClose = true;
            Close();
        }
    }
}

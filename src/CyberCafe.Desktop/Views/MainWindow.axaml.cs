using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input.Platform;
using CyberCafe.Desktop.Services;
using CyberCafe.Desktop.ViewModels;

namespace CyberCafe.Desktop.Views;

public partial class MainWindow : Window
{
    private readonly AppServices _services;
    private readonly MainViewModel _viewModel;

    // Constructor sin argumentos para el cargador XAML de Avalonia.
    public MainWindow()
        : this(new AppServices())
    {
    }

    public MainWindow(AppServices services)
    {
        _services = services;
        InitializeComponent();

        _viewModel = new MainViewModel(services, services.Ui);
        DataContext = _viewModel;

        _viewModel.LogoutRequested += OnLogout;
        _viewModel.Settings.CopyRequested += OnCopyRequested;
        App.AttachHideToTray(this);

        Opened += async (_, _) =>
        {
            _services.Ui.Owner = this;
            await _viewModel.InitializeAsync();
        };

        // La X solo oculta la ventana, así que el ViewModel debe seguir vivo.
        // Se libera al cerrar de verdad (salir o cerrar turno), no al ocultar.
        Closed += (_, _) => _viewModel.Dispose();
    }

    private async void OnCopyRequested(string key)
    {
        if (Clipboard is not null)
        {
            await Clipboard.SetTextAsync(key);
        }

        await _services.Ui.MessageAsync(
            "Clave copiada",
            "La clave del agente está en el portapapeles. Pégala en el programa de la PC cliente.");
    }

    private void OnLogout()
    {
        _viewModel.Dispose();
        _services.Session.Clear();
        _services.SessionStore.Clear();

        var login = new LoginWindow(_services);

        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = login;
            login.ShowInTaskbar = true;
            login.Show();
        }

        _services.AllowWindowClose = true;
        Close();
    }
}

using System.Collections.ObjectModel;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CyberCafe.Contracts;
using CyberCafe.Desktop.Services;

namespace CyberCafe.Desktop.ViewModels;

public partial class LoginViewModel : ObservableObject
{
    private readonly AppServices _services;

    public LoginViewModel(AppServices services)
    {
        _services = services;
    }

    public ObservableCollection<ProfileCardViewModel> Profiles { get; } = [];

    public event Action<LoginResult>? LoginSucceeded;

    [ObservableProperty]
    private ProfileCardViewModel? _selectedProfile;

    [ObservableProperty]
    private string _password = string.Empty;

    [ObservableProperty]
    private string _message = string.Empty;

    [ObservableProperty]
    private bool _hasError;

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private bool _isReady;

    [ObservableProperty]
    private string _serverText = "Iniciando central…";

    [ObservableProperty]
    private string _databaseText = string.Empty;

    [ObservableProperty]
    private string _logoImageSource = string.Empty;

    public Bitmap? LogoImage => ProductImageCache.Load(LogoImageSource);

    public bool HasLogo => LogoImage is not null;

    partial void OnLogoImageSourceChanged(string value)
    {
        OnPropertyChanged(nameof(LogoImage));
        OnPropertyChanged(nameof(HasLogo));
    }

    public bool IsMessageVisible => !string.IsNullOrWhiteSpace(Message);

    public IBrush MessageBrush => HasError ? Palette.Danger : Palette.Success;

    partial void OnMessageChanged(string value) => OnPropertyChanged(nameof(IsMessageVisible));

    partial void OnHasErrorChanged(bool value) => OnPropertyChanged(nameof(MessageBrush));

    public async Task InitializeAsync()
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        HasError = false;
        Message = string.Empty;

        try
        {
            await _services.InitializeAsync();
            var snapshot = await _services.Central.GetSnapshotAsync(null);

            LogoImageSource = snapshot.LogoImage ?? string.Empty;

            Profiles.Clear();
            foreach (var employee in snapshot.Employees.Where(x => x.IsActive))
            {
                Profiles.Add(new ProfileCardViewModel(employee, SelectProfile));
            }

            var address = snapshot.Network.LocalAddresses
                .FirstOrDefault(x => x != "127.0.0.1")
                ?? snapshot.Network.LocalAddresses.FirstOrDefault()
                ?? "127.0.0.1";

            ServerText = $"Central activa en {address}:{snapshot.Network.Port}";
            DatabaseText = snapshot.Network.DatabasePath;
            IsReady = true;

            if (await TryRestoreSessionAsync(snapshot))
            {
                return;
            }

            if (Profiles.Count > 0)
            {
                SelectProfile(Profiles[0]);
            }
        }
        catch (Exception ex)
        {
            HasError = true;
            Message = "No se pudo iniciar la central. Revisa el puerto 5080 y los permisos de la carpeta de datos.";
            ServerText = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task<bool> TryRestoreSessionAsync(CentralSnapshot snapshot)
    {
        var rememberedId = _services.SessionStore.Load();
        if (rememberedId is null)
        {
            return false;
        }

        var employee = snapshot.Employees.FirstOrDefault(
            x => x.Id == rememberedId.Value && x.IsActive);
        if (employee is null)
        {
            _services.SessionStore.Clear();
            return false;
        }

        var profile = Profiles.FirstOrDefault(x => x.Id == employee.Id);
        if (profile is not null)
        {
            SelectProfile(profile);
        }

        var restored = await _services.Central.GetSnapshotAsync(employee.Id);
        LoginSucceeded?.Invoke(
            new LoginResult(true, "Sesión restaurada.", employee, false, restored.CurrentShift));
        return true;
    }

    private void SelectProfile(ProfileCardViewModel profile)
    {
        SelectedProfile = profile;
        foreach (var item in Profiles)
        {
            item.IsSelected = ReferenceEquals(item, profile);
        }
    }

    [RelayCommand]
    private void ChooseProfile(ProfileCardViewModel? profile)
    {
        if (profile is not null)
        {
            SelectProfile(profile);
        }
    }

    [RelayCommand]
    private async Task LoginAsync()
    {
        if (IsBusy)
        {
            return;
        }

        HasError = false;
        Message = string.Empty;

        if (SelectedProfile is null)
        {
            HasError = true;
            Message = "Selecciona un perfil.";
            return;
        }

        if (string.IsNullOrWhiteSpace(Password))
        {
            HasError = true;
            Message = "Escribe la contraseña.";
            return;
        }

        IsBusy = true;
        try
        {
            var result = await _services.Central.LoginAsync(SelectedProfile.Id, Password);
            if (!result.Success)
            {
                HasError = true;
                Message = result.Message;
                return;
            }

            Password = string.Empty;
            Message = result.Message;
            _services.SessionStore.Save(SelectedProfile.Id);
            LoginSucceeded?.Invoke(result);
        }
        catch (Exception ex)
        {
            HasError = true;
            Message = $"Error al ingresar: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }
}

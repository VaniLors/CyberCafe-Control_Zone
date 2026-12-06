using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CyberCafe.Contracts;
using CyberCafe.Desktop.Services;
using CyberCafe.Domain;

namespace CyberCafe.Desktop.ViewModels;

public partial class MainViewModel : ObservableObject
{
    private readonly AppServices _services;
    private readonly UiService _ui;
    private readonly DispatcherTimer _timer;
    private readonly SemaphoreSlim _refreshGate = new(1, 1);
    private int _tick;
    private CentralSnapshot? _lastSnapshot;
    private bool _disposed;

    public MainViewModel(AppServices services, UiService ui)
    {
        _services = services;
        _ui = ui;

        Pcs = new ResourceModuleViewModel(ResourceType.Pc, "PCs", services, ui, RefreshAsync);
        Billares = new ResourceModuleViewModel(ResourceType.Billar, "billares", services, ui, RefreshAsync);
        Consolas = new ResourceModuleViewModel(ResourceType.Ps5, "consolas", services, ui, RefreshAsync);
        OtherServices = new OtherServicesViewModel(services, ui, RefreshAsync);
        Cash = new CashViewModel(services, ui, RefreshAsync);
        Products = new ProductsViewModel(services, RefreshAsync);
        Settings = new SettingsViewModel(services, RefreshSnapshotAsync);
        Alarm = new AlarmViewModel(services.Alarm);

        _services.Central.Changed += OnCentralChanged;
        _services.Central.SessionTimeExpired += OnSessionTimeExpired;

        _timer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(1),
        };
        _timer.Tick += OnTimerTick;
        _timer.Start();

        UpdateClock();
    }

    public ResourceModuleViewModel Pcs { get; }
    public ResourceModuleViewModel Billares { get; }
    public ResourceModuleViewModel Consolas { get; }
    public OtherServicesViewModel OtherServices { get; }
    public CashViewModel Cash { get; }
    public ProductsViewModel Products { get; }
    public SettingsViewModel Settings { get; }
    public AlarmViewModel Alarm { get; }

    public event Action? LogoutRequested;

    [ObservableProperty]
    private object? _currentPage;

    [ObservableProperty]
    private string _pageTitle = "PCs";

    [ObservableProperty]
    private bool _isPcsActive;

    [ObservableProperty]
    private bool _isBillarActive;

    [ObservableProperty]
    private bool _isConsolasActive;

    [ObservableProperty]
    private bool _isOtherServicesActive;

    [ObservableProperty]
    private bool _isCashActive;

    [ObservableProperty]
    private bool _isProductsActive;

    [ObservableProperty]
    private bool _isSettingsActive;

    [ObservableProperty]
    private string _clockText = string.Empty;

    [ObservableProperty]
    private string _dateText = string.Empty;

    [ObservableProperty]
    private string _employeeText = string.Empty;

    [ObservableProperty]
    private string _employeeInitials = "?";

    [ObservableProperty]
    private string _employeePhotoSource = string.Empty;

    public Bitmap? EmployeePhoto => ProductImageCache.Load(EmployeePhotoSource);

    public bool HasEmployeePhoto => EmployeePhoto is not null;

    partial void OnEmployeePhotoSourceChanged(string value)
    {
        OnPropertyChanged(nameof(EmployeePhoto));
        OnPropertyChanged(nameof(HasEmployeePhoto));
    }

    [ObservableProperty]
    private bool _showProfileEditButton;

    [ObservableProperty]
    private string _roleText = string.Empty;

    [ObservableProperty]
    private string _shiftText = "Sin turno abierto";

    [ObservableProperty]
    private bool _hasShift;

    [ObservableProperty]
    private bool _isOwner;

    public IBrush ShiftBrush => HasShift ? Palette.Success : Palette.Warning;

    partial void OnHasShiftChanged(bool value) => OnPropertyChanged(nameof(ShiftBrush));

    [ObservableProperty]
    private string _logoImageSource = string.Empty;

    public Bitmap? LogoImage => ProductImageCache.Load(LogoImageSource);

    public bool HasLogo => LogoImage is not null;

    partial void OnLogoImageSourceChanged(string value)
    {
        OnPropertyChanged(nameof(LogoImage));
        OnPropertyChanged(nameof(HasLogo));
    }

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    public async Task InitializeAsync()
    {
        if (_disposed)
        {
            return;
        }

        await RefreshAsync();
        ShowPcs();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _timer.Stop();
        _services.Central.Changed -= OnCentralChanged;
        _services.Central.SessionTimeExpired -= OnSessionTimeExpired;
        Alarm.Reset();
        _refreshGate.Dispose();
    }

    private void UpdateClock()
    {
        var now = DateTime.Now;
        ClockText = now.ToString("HH:mm:ss");
        DateText = now.ToString("ddd dd/MM/yyyy", Fmt.Culture);
    }

    private async void OnTimerTick(object? sender, EventArgs e)
    {
        if (_disposed)
        {
            return;
        }

        UpdateClock();
        _tick++;

        if (_tick % 3 == 0)
        {
            await RefreshAsync();
        }
        else
        {
            Pcs.Tick();
            Billares.Tick();
            Consolas.Tick();
        }
    }

    private void OnCentralChanged()
    {
        Dispatcher.UIThread.Post(() => _ = RefreshAsync());
    }

    private void OnSessionTimeExpired(SessionExpiredNotice notice)
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (!_disposed)
            {
                Alarm.Notify(notice);
            }
        });
    }

    public async Task<CentralSnapshot?> RefreshSnapshotAsync()
    {
        if (_disposed)
        {
            return _lastSnapshot;
        }

        if (_services.Session.EmployeeId is null)
        {
            return null;
        }

        await _refreshGate.WaitAsync();
        try
        {
            var snapshot = await _services.Central.GetSnapshotAsync(_services.Session.EmployeeId.Value);
            _lastSnapshot = snapshot;
            _services.Session.UpdateShift(snapshot.CurrentShift);
            Apply(snapshot);
            return snapshot;
        }
        catch (Exception ex)
        {
            StatusMessage = $"No se pudo actualizar la información: {ex.Message}";
            return _lastSnapshot;
        }
        finally
        {
            _refreshGate.Release();
        }
    }

    public async Task RefreshAsync()
    {
        await RefreshSnapshotAsync();
    }

    private void Apply(CentralSnapshot snapshot)
    {
        IsOwner = snapshot.IsOwner;
        HasShift = snapshot.CurrentShift is not null;
        ShiftText = snapshot.CurrentShift is null
            ? "Sin turno abierto"
            : $"Caja abierta · esperado {Fmt.Money(snapshot.CurrentShift.ExpectedCash)}";

        if (snapshot.CurrentEmployee is not null)
        {
            EmployeeText = snapshot.CurrentEmployee.DisplayName;
            RoleText = snapshot.IsOwner ? "Dueño" : "Personal de turno";
            EmployeeInitials = BuildInitials(snapshot.CurrentEmployee.DisplayName);
            EmployeePhotoSource = snapshot.CurrentEmployee.PhotoSource ?? string.Empty;
            _services.Session.UpdateEmployee(snapshot.CurrentEmployee);
        }
        else
        {
            EmployeeText = string.Empty;
            RoleText = string.Empty;
            EmployeeInitials = "?";
            EmployeePhotoSource = string.Empty;
        }

        _services.Session.UpdateQrPaymentImage(snapshot.QrPaymentImage);
        _services.Session.UpdateLogoImage(snapshot.LogoImage);
        LogoImageSource = snapshot.LogoImage ?? string.Empty;
        Alarm.SetSoundSource(snapshot.AlarmSound);

        Pcs.ApplySnapshot(snapshot);
        Billares.ApplySnapshot(snapshot);
        Consolas.ApplySnapshot(snapshot);
        OtherServices.ApplySnapshot(snapshot);
        Cash.ApplySnapshot(snapshot);
        Products.ApplySnapshot(snapshot);
    }

    [RelayCommand]
    private void ShowPcs()
    {
        CurrentPage = Pcs;
        PageTitle = "PCs";
        SetActive(pcs: true);
        Pcs.Tick();
    }

    [RelayCommand]
    private void ShowBillar()
    {
        CurrentPage = Billares;
        PageTitle = "Billar";
        SetActive(billar: true);
        Billares.Tick();
    }

    [RelayCommand]
    private void ShowConsolas()
    {
        CurrentPage = Consolas;
        PageTitle = "Consolas";
        SetActive(consolas: true);
        Consolas.Tick();
    }

    [RelayCommand]
    private void ShowOtherServices()
    {
        CurrentPage = OtherServices;
        PageTitle = "Otros servicios";
        SetActive(others: true);
    }

    [RelayCommand]
    private void ShowCash()
    {
        CurrentPage = Cash;
        PageTitle = "Caja y turnos";
        SetActive(cash: true);
    }

    [RelayCommand]
    private void ShowProducts()
    {
        CurrentPage = Products;
        PageTitle = "Productos";
        SetActive(products: true);
    }

    [RelayCommand]
    private void ShowSettings()
    {
        if (!IsOwner)
        {
            StatusMessage = "Solo el dueño puede abrir Ajustes.";
            return;
        }

        if (_lastSnapshot is not null)
        {
            Settings.Reload(_lastSnapshot);
        }

        CurrentPage = Settings;
        PageTitle = "Ajustes";
        SetActive(settings: true);
    }

    private void SetActive(
        bool pcs = false,
        bool billar = false,
        bool consolas = false,
        bool others = false,
        bool cash = false,
        bool products = false,
        bool settings = false)
    {
        IsPcsActive = pcs;
        IsBillarActive = billar;
        IsConsolasActive = consolas;
        IsOtherServicesActive = others;
        IsCashActive = cash;
        IsProductsActive = products;
        IsSettingsActive = settings;
    }

    [RelayCommand]
    private async Task OpenShiftFromHeaderAsync()
    {
        if (await _ui.OpenShiftAsync())
        {
            await RefreshAsync();
        }
    }

    [RelayCommand]
    private async Task CloseShiftFromHeaderAsync()
    {
        var shift = _lastSnapshot?.CurrentShift ?? _services.Session.Shift;
        if (shift is null)
        {
            return;
        }

        if (await _ui.CloseShiftAsync(shift))
        {
            await RefreshAsync();
        }
    }

    /// <summary>Muestra u oculta el botón Editar al pulsar la tarjeta del perfil.</summary>
    [RelayCommand]
    private void ToggleProfileEdit()
        => ShowProfileEditButton = !ShowProfileEditButton;

    [RelayCommand]
    private async Task EditProfileAsync()
    {
        var employee = _lastSnapshot?.CurrentEmployee ?? _services.Session.Employee;
        if (employee is null || _services.Session.EmployeeId is null)
        {
            return;
        }

        var request = await _ui.EditEmployeeProfileAsync(employee, IsOwner);
        if (request is null)
        {
            return;
        }

        StatusMessage = "Guardando perfil...";
        var result = await _services.Central.UpdateEmployeeProfileAsync(
            request,
            _services.Session.EmployeeId.Value);

        StatusMessage = result.Message;
        if (result.Success)
        {
            ShowProfileEditButton = false;
            await RefreshAsync();
        }
    }

    [RelayCommand]
    private async Task LogoutAsync()
    {
        // No se puede cerrar el perfil con un turno abierto: primero hay que cerrar
        // la caja en «Caja y turnos».
        var shift = _lastSnapshot?.CurrentShift ?? _services.Session.Shift;
        if (shift is not null)
        {
            await _ui.MessageAsync(
                "Turno abierto",
                "Tu turno de caja sigue abierto. Para cerrar sesión, primero debes cerrar tu turno en «Caja y turnos».");
            return;
        }

        if (await _ui.ConfirmLogoutAsync())
        {
            LogoutRequested?.Invoke();
        }
    }

    private static string BuildInitials(string name)
    {
        var parts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
        {
            return "?";
        }

        return parts.Length == 1
            ? parts[0][..1].ToUpperInvariant()
            : string.Concat(parts.Take(2).Select(x => x[..1].ToUpperInvariant()));
    }
}

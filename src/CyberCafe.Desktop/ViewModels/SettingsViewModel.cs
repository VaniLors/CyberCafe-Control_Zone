using System.Collections.ObjectModel;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CyberCafe.Contracts;
using CyberCafe.Desktop.Services;
using CyberCafe.Domain;

namespace CyberCafe.Desktop.ViewModels;

public partial class SettingsViewModel : ObservableObject
{
    private readonly AppServices _services;
    private readonly Func<Task<CentralSnapshot?>> _refreshSnapshot;
    private IReadOnlyList<RatePlanView> _rates = [];

    public SettingsViewModel(
        AppServices services,
        Func<Task<CentralSnapshot?>> refreshSnapshot)
    {
        _services = services;
        _refreshSnapshot = refreshSnapshot;
        NewResourceType = Options.ResourceTypes[0];
    }

    public ObservableCollection<RatePlanEditorViewModel> Rates { get; } = [];
    public ObservableCollection<ResourceEditorViewModel> Resources { get; } = [];
    public ObservableCollection<EmployeeProfileViewModel> Employees { get; } = [];
    public ObservableCollection<RatePlanView> NewResourceRates { get; } = [];

    public IReadOnlyList<TypeOption> NewResourceTypes => Options.ResourceTypes;

    public event Action<string>? CopyRequested;

    [ObservableProperty]
    private string _serverName = string.Empty;

    [ObservableProperty]
    private string _addressesText = string.Empty;

    [ObservableProperty]
    private string _portText = string.Empty;

    [ObservableProperty]
    private string _agentKey = string.Empty;

    [ObservableProperty]
    private string _databasePath = string.Empty;

    [ObservableProperty]
    private string _connectionText = string.Empty;

    [ObservableProperty]
    private string _feedback = string.Empty;

    [ObservableProperty]
    private bool _isError;

    [ObservableProperty]
    private string _staffOwnerPassword = string.Empty;

    [ObservableProperty]
    private string _staffNewPassword = string.Empty;

    [ObservableProperty]
    private string _ownerCurrentPassword = string.Empty;

    [ObservableProperty]
    private string _ownerNewPassword = string.Empty;

    [ObservableProperty]
    private string _qrImageSource = string.Empty;

    [ObservableProperty]
    private string _logoImageSource = string.Empty;

    [ObservableProperty]
    private string _newEmployeeName = string.Empty;

    [ObservableProperty]
    private string _newResourceName = string.Empty;

    [ObservableProperty]
    private TypeOption? _newResourceType;

    [ObservableProperty]
    private RatePlanView? _newResourceRate;

    [ObservableProperty]
    private bool _isCreatingRate;

    [ObservableProperty]
    private string _newResourcePriceText = "4.00";

    public bool UseExistingRate => !IsCreatingRate;

    partial void OnNewResourceTypeChanged(TypeOption? value) => RebuildNewResourceRates();

    partial void OnIsCreatingRateChanged(bool value) => OnPropertyChanged(nameof(UseExistingRate));

    private void RebuildNewResourceRates()
    {
        var type = NewResourceType?.Value ?? ResourceType.Pc;

        NewResourceRates.Clear();
        foreach (var rate in _rates.Where(x => x.ResourceType == type))
        {
            NewResourceRates.Add(rate);
        }

        NewResourceRate = NewResourceRates.FirstOrDefault();
        IsCreatingRate = NewResourceRates.Count == 0;
        OnPropertyChanged(nameof(UseExistingRate));
    }

    [ObservableProperty]
    private string _alarmSoundSource = string.Empty;

    public string AlarmSoundFileName => string.IsNullOrWhiteSpace(AlarmSoundSource)
        ? "Sonido por defecto"
        : Path.GetFileName(AlarmSoundSource.Replace('\\', '/'));

    public string AlarmSoundStatus => string.IsNullOrWhiteSpace(AlarmSoundSource)
        ? "Se usará el timbre propio de la central."
        : IsManagedAlarmSource
            ? "Audio guardado en la carpeta del sistema."
            : "El audio se copiará a la carpeta del sistema al guardar.";

    private bool IsManagedAlarmSource =>
        AlarmSoundSource.Trim()
            .Replace('\\', '/')
            .StartsWith("sounds/", StringComparison.OrdinalIgnoreCase);

    partial void OnAlarmSoundSourceChanged(string value)
    {
        OnPropertyChanged(nameof(AlarmSoundFileName));
        OnPropertyChanged(nameof(AlarmSoundStatus));
    }

    public Bitmap? QrImage => ProductImageCache.Load(QrImageSource);

    public bool HasQrImage => QrImage is not null;

    public string QrImageStatus => string.IsNullOrWhiteSpace(QrImageSource)
        ? "Sin imagen. Los clientes no verán un QR al elegir pago por transferencia."
        : IsQrWebUrl
            ? "La imagen se descargará y guardará localmente al guardar."
            : "La imagen se copiará a la carpeta del sistema al guardar.";

    private bool IsQrWebUrl =>
        QrImageSource.Trim().StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
        QrImageSource.Trim().StartsWith("https://", StringComparison.OrdinalIgnoreCase);

    partial void OnQrImageSourceChanged(string value)
    {
        OnPropertyChanged(nameof(QrImage));
        OnPropertyChanged(nameof(HasQrImage));
        OnPropertyChanged(nameof(QrImageStatus));
    }

    public Bitmap? LogoImage => ProductImageCache.Load(LogoImageSource);

    public bool HasLogo => LogoImage is not null;

    public string LogoImageStatus => string.IsNullOrWhiteSpace(LogoImageSource)
        ? "Sin logo. Se muestra el monograma CC por defecto."
        : IsLogoWebUrl
            ? "La imagen se descargará y guardará localmente al guardar."
            : "La imagen se copiará a la carpeta del sistema al guardar.";

    private bool IsLogoWebUrl =>
        LogoImageSource.Trim().StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
        LogoImageSource.Trim().StartsWith("https://", StringComparison.OrdinalIgnoreCase);

    partial void OnLogoImageSourceChanged(string value)
    {
        OnPropertyChanged(nameof(LogoImage));
        OnPropertyChanged(nameof(HasLogo));
        OnPropertyChanged(nameof(LogoImageStatus));
    }

    public IBrush FeedbackBrush => IsError ? Palette.Danger : Palette.Success;

    public bool IsFeedbackVisible => !string.IsNullOrWhiteSpace(Feedback);

    partial void OnIsErrorChanged(bool value) => OnPropertyChanged(nameof(FeedbackBrush));

    partial void OnFeedbackChanged(string value) => OnPropertyChanged(nameof(IsFeedbackVisible));

    public void Reload(CentralSnapshot snapshot)
    {
        ServerName = snapshot.Network.ServerName;
        AddressesText = snapshot.Network.LocalAddresses.Count == 0
            ? "Sin direcciones detectadas"
            : string.Join("  ·  ", snapshot.Network.LocalAddresses);
        PortText = snapshot.Network.Port.ToString();
        AgentKey = snapshot.Network.AgentKey;
        DatabasePath = snapshot.Network.DatabasePath;
        ConnectionText =
            $"{snapshot.Network.ConnectedAgents} de {snapshot.ClientAgentsConfigured} PCs conectadas";
        QrImageSource = snapshot.QrPaymentImage ?? string.Empty;
        LogoImageSource = snapshot.LogoImage ?? string.Empty;
        AlarmSoundSource = snapshot.AlarmSound ?? string.Empty;

        _rates = snapshot.Rates.ToList();
        RebuildNewResourceRates();

        Rates.Clear();
        foreach (var rate in snapshot.Rates)
        {
            Rates.Add(new RatePlanEditorViewModel(rate));
        }

        Resources.Clear();
        foreach (var resource in snapshot.Resources.OrderBy(x => x.Type).ThenBy(x => x.Code))
        {
            Resources.Add(new ResourceEditorViewModel(resource, _rates));
        }

        Employees.Clear();
        foreach (var employee in snapshot.Employees)
        {
            Employees.Add(new EmployeeProfileViewModel(employee));
        }
    }

    [RelayCommand]
    private void CopyAgentKey() => CopyRequested?.Invoke(AgentKey);

    [RelayCommand]
    private async Task RefreshAsync()
    {
        var snapshot = await _refreshSnapshot();
        if (snapshot is not null)
        {
            Reload(snapshot);
            SetFeedback("Datos actualizados.", false);
        }
    }

    [RelayCommand]
    private async Task SaveRateAsync(RatePlanEditorViewModel? editor)
    {
        if (editor is null || _services.Session.EmployeeId is null)
        {
            return;
        }

        var request = editor.Build(out var error);
        if (request is null)
        {
            SetFeedback(error, true);
            return;
        }

        var result = await _services.Central.UpdateRatePlanAsync(
            request,
            _services.Session.EmployeeId.Value);

        SetFeedback(result.Message, !result.Success);
        if (result.Success)
        {
            await RefreshAsync();
        }
    }

    [RelayCommand]
    private async Task AddSimpleResourceAsync()
    {
        if (_services.Session.EmployeeId is null)
        {
            return;
        }

        var name = NewResourceName.Trim();
        if (name.Length == 0)
        {
            SetFeedback("Escribe el nombre del equipo.", true);
            return;
        }

        if (NewResourceType is null)
        {
            SetFeedback("Selecciona el tipo de equipo.", true);
            return;
        }

        int? ratePlanId = null;
        decimal? pricePerHour = null;

        if (IsCreatingRate)
        {
            pricePerHour = Fmt.ParseMoney(NewResourcePriceText);
            if (pricePerHour < 0)
            {
                SetFeedback("El precio por hora no puede ser negativo.", true);
                return;
            }
        }
        else
        {
            if (NewResourceRate is null)
            {
                SetFeedback("Selecciona una tarifa existente o marca «Crear tarifa nueva».", true);
                return;
            }

            ratePlanId = NewResourceRate.Id;
        }

        SetFeedback("Agregando equipo...", false);

        var result = await _services.Central.CreateResourceQuickAsync(
            new QuickResourceRequest(name, NewResourceType.Value, ratePlanId, pricePerHour),
            _services.Session.EmployeeId.Value);

        SetFeedback(result.Message, !result.Success);
        if (result.Success)
        {
            NewResourceName = string.Empty;
            NewResourcePriceText = "4.00";
            await RefreshAsync();
        }
    }

    [RelayCommand]
    private async Task EditResourceAsync(ResourceEditorViewModel? editor)
    {
        if (editor is null || _services.Session.EmployeeId is null)
        {
            return;
        }

        var request = await _services.Ui.AddResourceAsync(editor);
        if (request is null)
        {
            return;
        }

        var result = await _services.Central.UpsertResourceAsync(
            request,
            _services.Session.EmployeeId.Value);

        SetFeedback(result.Message, !result.Success);
        if (result.Success)
        {
            await RefreshAsync();
        }
    }

    [RelayCommand]
    private async Task ToggleResourceActiveAsync(ResourceEditorViewModel? editor)
    {
        if (editor is null || _services.Session.EmployeeId is null)
        {
            return;
        }

        var request = editor.Build(out var error);
        if (request is null)
        {
            SetFeedback(error, true);
            return;
        }

        var result = await _services.Central.UpsertResourceAsync(
            request with { IsActive = !editor.IsActive },
            _services.Session.EmployeeId.Value);

        SetFeedback(result.Message, !result.Success);
        if (result.Success)
        {
            await RefreshAsync();
        }
    }

    [RelayCommand]
    private async Task PickQrImageAsync()
    {
        var path = await _services.Ui.PickImageFileAsync("Elegir imagen del QR de pago");
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        QrImageSource = path;
        SetFeedback("Imagen elegida. Guarda el QR para aplicarla a los cobros.", false);
    }

    [RelayCommand]
    private void ClearQrImage()
    {
        QrImageSource = string.Empty;
        SetFeedback("Imagen quitada. Guarda el cambio para dejar de mostrarla.", false);
    }

    [RelayCommand]
    private async Task SaveQrImageAsync()
    {
        if (_services.Session.EmployeeId is null)
        {
            return;
        }

        SetFeedback("Guardando imagen del QR...", false);

        var result = await _services.Central.UpdateQrPaymentImageAsync(
            QrImageSource,
            _services.Session.EmployeeId.Value);

        SetFeedback(result.Message, !result.Success);
        if (result.Success)
        {
            await RefreshAsync();
        }
    }

    [RelayCommand]
    private async Task PickLogoImageAsync()
    {
        var path = await _services.Ui.PickImageFileAsync("Elegir logo del negocio");
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        LogoImageSource = path;
        SetFeedback("Logo elegido. Guárdalo para aplicarlo en el acceso y en la barra lateral.", false);
    }

    [RelayCommand]
    private void ClearLogoImage()
    {
        LogoImageSource = string.Empty;
        SetFeedback("Logo quitado. Guarda el cambio para volver al monograma CC.", false);
    }

    [RelayCommand]
    private async Task SaveLogoImageAsync()
    {
        if (_services.Session.EmployeeId is null)
        {
            return;
        }

        SetFeedback("Guardando logo...", false);

        var result = await _services.Central.UpdateLogoImageAsync(
            LogoImageSource,
            _services.Session.EmployeeId.Value);

        SetFeedback(result.Message, !result.Success);
        if (result.Success)
        {
            await RefreshAsync();
        }
    }

    [RelayCommand]
    private async Task CreateEmployeeAsync()
    {
        if (_services.Session.EmployeeId is null)
        {
            return;
        }

        var name = NewEmployeeName.Trim();
        if (name.Length == 0)
        {
            SetFeedback("Escribe el nombre del nuevo perfil.", true);
            return;
        }

        SetFeedback("Creando perfil...", false);

        var result = await _services.Central.CreateEmployeeAsync(
            name,
            _services.Session.EmployeeId.Value);

        SetFeedback(result.Message, !result.Success);
        if (result.Success)
        {
            NewEmployeeName = string.Empty;
            await RefreshAsync();
        }
    }

    [RelayCommand]
    private async Task RemoveEmployeeAsync(EmployeeProfileViewModel? employee)
    {
        if (employee is null ||
            _services.Session.EmployeeId is null ||
            !employee.CanRemove)
        {
            return;
        }

        var confirmed = await _services.Ui.ConfirmDeleteProfileAsync(employee.DisplayName);
        if (!confirmed)
        {
            SetFeedback("Eliminación cancelada.", false);
            return;
        }

        SetFeedback("Eliminando perfil...", false);

        var result = await _services.Central.PurgeEmployeeAsync(
            employee.Id,
            _services.Session.EmployeeId.Value);

        SetFeedback(result.Message, !result.Success);
        if (result.Success)
        {
            await RefreshAsync();
        }
    }

    [RelayCommand]
    private async Task ReactivateEmployeeAsync(EmployeeProfileViewModel? employee)
    {
        if (employee is null ||
            _services.Session.EmployeeId is null ||
            !employee.CanReactivate)
        {
            return;
        }

        SetFeedback("Reactivando perfil...", false);

        var result = await _services.Central.ReactivateEmployeeAsync(
            employee.Id,
            _services.Session.EmployeeId.Value);

        SetFeedback(result.Message, !result.Success);
        if (result.Success)
        {
            await RefreshAsync();
        }
    }

    [RelayCommand]
    private async Task PickAlarmSoundAsync()
    {
        var path = await _services.Ui.PickAudioFileAsync();
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        AlarmSoundSource = path;

        var mp3 = Path.GetExtension(path).Equals(".mp3", StringComparison.OrdinalIgnoreCase);
        SetFeedback(
            mp3
                ? "MP3 elegido. Si no suena en otra PC, usa WAV: algunos Windows no traen el codec MP3. Pruébalo aquí antes de guardar."
                : "Audio elegido. Pruébalo y guárdalo para usarlo en la alarma.",
            false);
    }

    [RelayCommand]
    private void ClearAlarmSound()
    {
        AlarmSoundSource = string.Empty;
        SetFeedback("Audio quitado. Guarda el cambio para volver al sonido por defecto.", false);
    }

    [RelayCommand]
    private async Task SaveAlarmSoundAsync()
    {
        if (_services.Session.EmployeeId is null)
        {
            return;
        }

        SetFeedback("Guardando audio de la alarma...", false);

        var result = await _services.Central.UpdateAlarmSoundAsync(
            AlarmSoundSource,
            _services.Session.EmployeeId.Value);

        SetFeedback(result.Message, !result.Success);
        if (result.Success)
        {
            await RefreshAsync();
        }
    }

    [RelayCommand]
    private async Task TestAlarmSoundAsync()
    {
        _services.Alarm.Play(AlarmSoundSource);
        var error = _services.Alarm.LastError;
        if (!string.IsNullOrWhiteSpace(error))
        {
            SetFeedback(error, true);
            return;
        }

        SetFeedback("Reproduciendo el sonido de la alarma durante 5 segundos.", false);
        await Task.Delay(TimeSpan.FromSeconds(5));
        _services.Alarm.Stop();
        SetFeedback("Prueba terminada. Guarda el audio si te gusta cómo suena.", false);
    }

    [RelayCommand]
    private async Task SaveStaffPasswordAsync()
    {
        if (_services.Session.EmployeeId is null)
        {
            return;
        }

        var result = await _services.Central.ChangePasswordAsync(
            new ChangePasswordRequest(false, StaffOwnerPassword, StaffNewPassword),
            _services.Session.EmployeeId.Value);

        SetFeedback(result.Message, !result.Success);
        if (result.Success)
        {
            StaffOwnerPassword = string.Empty;
            StaffNewPassword = string.Empty;
        }
    }

    [RelayCommand]
    private async Task SaveOwnerPasswordAsync()
    {
        if (_services.Session.EmployeeId is null)
        {
            return;
        }

        var result = await _services.Central.ChangePasswordAsync(
            new ChangePasswordRequest(true, OwnerCurrentPassword, OwnerNewPassword),
            _services.Session.EmployeeId.Value);

        SetFeedback(result.Message, !result.Success);
        if (result.Success)
        {
            OwnerCurrentPassword = string.Empty;
            OwnerNewPassword = string.Empty;
        }
    }

    private void SetFeedback(string message, bool error)
    {
        Feedback = message;
        IsError = error;
        OnPropertyChanged(nameof(FeedbackBrush));
    }
}

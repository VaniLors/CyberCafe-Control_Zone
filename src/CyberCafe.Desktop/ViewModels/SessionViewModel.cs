using Avalonia.Media;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CyberCafe.Contracts;
using CyberCafe.Desktop.Services;
using CyberCafe.Domain;
using CyberCafe.Domain.Billing;

namespace CyberCafe.Desktop.ViewModels;

public partial class SessionViewModel : ObservableObject
{
    private readonly AppServices _services;
    private readonly UiService _ui;
    private readonly ResourceView _resource;
    private readonly BillingSnapshot _rate;
    private DateTimeOffset? _plannedEnd;
    private int _plannedMinutes;
    private decimal _prepaidAmount;

    public SessionViewModel(AppServices services, UiService ui, ResourceView resource)
    {
        _services = services;
        _ui = ui;
        _resource = resource;
        _rate = new BillingSnapshot(
            resource.PricePerHour,
            resource.MinimumMinutes,
            resource.BillingIncrementMinutes,
            0);

        _plannedEnd = resource.PlannedEndAt;
        _plannedMinutes = resource.PlannedMinutes ?? 0;
        _prepaidAmount = resource.PrepaidAmount;

        SelectedPayment = Options.Payments[0];
        CustomMinutes = "60";
        StartMinutes = 60;
        UpdateRateExamples();
        Tick();
    }

    public event Action<bool>? CloseRequested;

    public bool IsOwner => _services.Session.IsOwner;
    public bool IsPc => _resource.Type == ResourceType.Pc;
    public bool IsBillar => _resource.Type == ResourceType.Billar;
    public bool IsConsolas => _resource.Type == ResourceType.Ps5;
    public bool IsInUse => _resource.SessionId is not null &&
                           _resource.Status == ResourceLiveStatus.InUse;
    public bool ShowStart => !IsInUse;
    public bool IsPrepaid => _resource.Mode == SessionMode.Prepaid;
    public bool IsMaintenance => _resource.Status == ResourceLiveStatus.Maintenance;
    public bool IsOffline => _resource.Status == ResourceLiveStatus.Offline;

    public bool CanToggleMaintenance => IsOwner && IsPc && !IsInUse;
    public bool CanUsePower => IsPc;
    public bool CanCancelSession => IsInUse
        && _resource.Mode == SessionMode.Open
        && _resource.StartedAt is not null
        && (DateTimeOffset.UtcNow - _resource.StartedAt.Value) < TimeSpan.FromMinutes(5);
    public bool ShowPrepaidDetails => IsInUse && IsPrepaid;
    public bool ShowLive => IsInUse;
    public bool ShowExtend => IsInUse && IsPrepaid;
    public bool ShowControlPanel => IsPc;
    public bool CanMonitor => IsPc && _resource.AgentOnline;
    public bool CanMove => IsInUse && _resource.SessionId is not null;
    public bool ShowMovePanel => IsBillar || IsConsolas;

    public string MoveButtonText => IsPc
        ? "Cambiar PC"
        : IsBillar
            ? "Cambiar billar"
            : IsConsolas
                ? "Cambiar consola"
                : "Cambiar equipo";

    public IReadOnlyList<PaymentOption> PaymentOptionsProxy => Options.Payments;
    public IReadOnlyList<int> ControllerOptions { get; } = [1, 2, 3, 4];
    public bool CanSelectControllers => IsConsolas && !IsInUse;
    public bool HasControllers => ControllerCount > 1;
    public string ControllerText => HasControllers ? $"{ControllerCount} mandos" : "1 mando";
    public string ControllerRateText => CanSelectControllers
        ? $"{Fmt.Money(_resource.PricePerHour * SelectedControllerCount)} por hora ({SelectedControllerCount} mando(s))"
        : RateText;

    [ObservableProperty]
    private int _selectedControllerCount = 1;

    public int ControllerCount => _resource.ControllerCount < 1 ? 1 : _resource.ControllerCount;

    private BillingSnapshot CurrentRate => CanSelectControllers
        ? _rate with { PricePerHour = _rate.PricePerHour * SelectedControllerCount }
        : _rate;

    partial void OnSelectedControllerCountChanged(int value)
    {
        OnPropertyChanged(nameof(ControllerRateText));
        UpdateRateExamples();
        OnStartMinutesChanged(StartMinutes);
    }

    public bool IsQrSelected => SelectedPayment.Value == PaymentMethod.Qr;

    public Bitmap? QrImage => ProductImageCache.Load(_services.Session.QrPaymentImageSource);

    public bool HasQrImage => QrImage is not null;

    public bool ShowQrPaymentPanel => IsQrSelected;

    public string QrPaymentTitle => HasQrImage
        ? "Escanea el QR para pagar"
        : "QR sin imagen configurada";

    public string QrPaymentHint => HasQrImage
        ? "Muestra esta imagen al cliente. Cuando el pago llegue a tu cuenta, confirma el cobro."
        : "El dueño puede cargar la imagen del QR en Ajustes → Pagos QR.";

    public IBrush ExtraBrush => HasExtra ? Palette.Warning : Palette.Muted;

    public string Name => _resource.Name;
    public string Code => _resource.Code;
    public string TypeLabel => Options.TypeLabel(_resource.Type);
    public string Subtitle => $"{_resource.Code} · {TypeLabel} · {Fmt.Money(_resource.PricePerHour)}/h";
    public string IpText => string.IsNullOrWhiteSpace(_resource.IpAddress)
        ? "IP sin asignar"
        : _resource.IpAddress!;

    public string StatusLabel => _resource.Status switch
    {
        ResourceLiveStatus.InUse => IsPrepaid ? "Prepago en curso" : "Sesión libre en curso",
        ResourceLiveStatus.Available => "Disponible",
        ResourceLiveStatus.Locked => "PC bloqueada y lista",
        ResourceLiveStatus.Offline => "Sin conexión con la central",
        ResourceLiveStatus.Maintenance => "En mantenimiento",
        _ => "—",
    };

    public IBrush StatusBrush => _resource.Status switch
    {
        ResourceLiveStatus.InUse => Palette.Accent,
        ResourceLiveStatus.Available => Palette.Success,
        ResourceLiveStatus.Locked => Palette.Slate,
        ResourceLiveStatus.Offline => Palette.Danger,
        ResourceLiveStatus.Maintenance => Palette.Warning,
        _ => Palette.Slate,
    };

    public string RateText => $"{Fmt.Money(_resource.PricePerHour)} por hora";
    public string RuleText =>
        $"Mínimo {_resource.MinimumMinutes} min · se cobra por bloques de {_resource.BillingIncrementMinutes} min";

    public string EmployeeText => string.IsNullOrWhiteSpace(_resource.EmployeeName)
        ? "—"
        : _resource.EmployeeName;

    public string StartedText => Fmt.Date(_resource.StartedAt);

    public string PlannedText => _plannedEnd is null
        ? "—"
        : $"{Fmt.Date(_plannedEnd)} ({Fmt.Duration(_plannedMinutes)})";

    public string MaintenanceButtonText => IsMaintenance
        ? "Terminar mantenimiento"
        : "Desbloquear 30 min (mantenimiento)";

    public string MaintenanceHint =>
        "Cualquier persona de turno puede desbloquear esta PC durante 30 minutos para mantenimiento. Al reiniciar vuelve a bloquearse.";

    [ObservableProperty]
    private PaymentOption _selectedPayment;

    [ObservableProperty]
    private int _startMinutes = 60;

    [ObservableProperty]
    private string _customMinutes = "60";

    [ObservableProperty]
    private string _prepaidPreviewText = string.Empty;

    [ObservableProperty]
    private string _rateExamplesText = string.Empty;

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    [ObservableProperty]
    private bool _hasError;

    [ObservableProperty]
    private bool _waiveExtra;

    [ObservableProperty]
    private string _liveElapsedText = "—";

    [ObservableProperty]
    private string _liveBillableText = "—";

    [ObservableProperty]
    private string _liveChargeText = "—";

    [ObservableProperty]
    private string _livePrepaidText = "—";

    [ObservableProperty]
    private string _liveExtraText = "—";

    [ObservableProperty]
    private string _liveRemainingText = "—";

    [ObservableProperty]
    private string _stopButtonText = "Cobrar y finalizar";

    [ObservableProperty]
    private bool _hasExtra;

    public bool HasStatus => !string.IsNullOrWhiteSpace(StatusMessage);

    public IBrush StatusMessageBrush => HasError ? Palette.Danger : Palette.Success;

    partial void OnStatusMessageChanged(string value) => OnPropertyChanged(nameof(HasStatus));

    partial void OnHasErrorChanged(bool value) => OnPropertyChanged(nameof(StatusMessageBrush));

    partial void OnHasExtraChanged(bool value) => OnPropertyChanged(nameof(ExtraBrush));

    partial void OnSelectedPaymentChanged(PaymentOption value)
    {
        OnPropertyChanged(nameof(IsQrSelected));
        OnPropertyChanged(nameof(QrImage));
        OnPropertyChanged(nameof(HasQrImage));
        OnPropertyChanged(nameof(ShowQrPaymentPanel));
        OnPropertyChanged(nameof(QrPaymentTitle));
        OnPropertyChanged(nameof(QrPaymentHint));
    }

    partial void OnCustomMinutesChanged(string value)
    {
        var minutes = Fmt.ParseInt(value);
        if (minutes > 0)
        {
            StartMinutes = minutes;
        }
    }

    partial void OnStartMinutesChanged(int value)
    {
        var amount = BillingCalculator.CalculateForMinutes(value, CurrentRate).Amount;
        PrepaidPreviewText = value <= 0
            ? "Escribe cuántos minutos."
            : $"{Fmt.Duration(value)} por {Fmt.Money(amount)}";
    }

    private void UpdateRateExamples()
    {
        var rate = CurrentRate;
        var half = BillingCalculator.CalculateForMinutes(30, rate);
        var hour = BillingCalculator.CalculateForMinutes(60, rate);
        var ninety = BillingCalculator.CalculateForMinutes(90, rate);
        RateExamplesText =
            $"30 min {Fmt.Money(half.Amount)} · 1 h {Fmt.Money(hour.Amount)} · 1 h 30 {Fmt.Money(ninety.Amount)}";
    }

    public void Tick()
    {
        if (!IsInUse || _resource.StartedAt is null)
        {
            return;
        }

        var now = DateTimeOffset.UtcNow;
        OnPropertyChanged(nameof(CanCancelSession));
        var billing = BillingCalculator.Calculate(_resource.StartedAt.Value, now, _rate);
        var extra = BillingCalculator.ExtraDue(billing.Amount, _prepaidAmount);

        LiveElapsedText = Fmt.Duration(billing.ElapsedMinutes);
        LiveBillableText = Fmt.Duration(billing.BillableMinutes);
        LiveChargeText = Fmt.Money(billing.Amount);
        LivePrepaidText = _prepaidAmount > 0 ? Fmt.Money(_prepaidAmount) : "—";
        LiveExtraText = _prepaidAmount > 0 ? Fmt.Money(extra) : "—";
        HasExtra = extra > 0;

        if (_plannedEnd is not null)
        {
            var remaining = _plannedEnd.Value - now;
            LiveRemainingText = remaining > TimeSpan.Zero
                ? Fmt.Duration(remaining)
                : $"Vencido hace {Fmt.Duration(remaining.Negate())}";
        }
        else
        {
            LiveRemainingText = "Tiempo libre";
        }

        StopButtonText = IsPrepaid
            ? extra > 0
                ? $"Cobrar extra {Fmt.Money(extra)} y finalizar"
                : "Finalizar sesión"
            : $"Cobrar {Fmt.Money(billing.Amount)} y finalizar";
    }

    [RelayCommand]
    private void SetMinutes(string? minutes)
    {
        var value = Fmt.ParseInt(minutes);
        if (value <= 0)
        {
            return;
        }

        CustomMinutes = value.ToString();
        StartMinutes = value;
    }

    [RelayCommand]
    private async Task StartOpenAsync()
    {
        if (_services.Session.EmployeeId is null)
        {
            return;
        }

        if (_services.Session.Shift is null)
        {
            Fail("Primero abre tu turno de caja.");
            return;
        }

        if (IsOffline)
        {
            Fail("Esta PC está desconectada. Revisa la red o el programa del cliente.");
            return;
        }

        var result = await _services.Central.StartSessionAsync(
            new StartSessionRequest(
                _resource.Id,
                SessionMode.Open,
                null,
                SelectedPayment.Value,
                ControllerCount: CanSelectControllers ? SelectedControllerCount : 1),
            _services.Session.EmployeeId.Value);

        if (!result.Success)
        {
            Fail(result.Message);
            return;
        }

        await _ui.MessageAsync("Sesión iniciada", result.Message);
        CloseRequested?.Invoke(true);
    }

    [RelayCommand]
    private async Task StartPrepaidAsync()
    {
        if (_services.Session.EmployeeId is null)
        {
            return;
        }

        if (_services.Session.Shift is null)
        {
            Fail("Primero abre tu turno de caja.");
            return;
        }

        if (StartMinutes <= 0)
        {
            Fail("Indica cuántos minutos va a usar el cliente.");
            return;
        }

        if (IsOffline)
        {
            Fail("Esta PC está desconectada. Revisa la red o el programa del cliente.");
            return;
        }

        var result = await _services.Central.StartSessionAsync(
            new StartSessionRequest(
                _resource.Id,
                SessionMode.Prepaid,
                StartMinutes,
                SelectedPayment.Value,
                ControllerCount: CanSelectControllers ? SelectedControllerCount : 1),
            _services.Session.EmployeeId.Value);

        if (!result.Success)
        {
            Fail(result.Message);
            return;
        }

        await _ui.MessageAsync("Prepago iniciado", result.Message);
        CloseRequested?.Invoke(true);
    }

    [RelayCommand]
    private async Task StopAsync()
    {
        if (_services.Session.EmployeeId is null || _resource.SessionId is null)
        {
            return;
        }

        var confirmed = await _ui.ConfirmAsync(
            "Finalizar sesión",
            $"{StopButtonText}. ¿Continuar?",
            "Cobrar y finalizar");

        if (!confirmed)
        {
            return;
        }

        var result = await _services.Central.StopSessionAsync(
            new StopSessionRequest(
                _resource.SessionId.Value,
                SelectedPayment.Value,
                WaiveExtra && IsOwner),
            _services.Session.EmployeeId.Value);

        if (!result.Success)
        {
            Fail(result.Message);
            return;
        }

        await _ui.MessageAsync("Sesión finalizada", result.Message);
        CloseRequested?.Invoke(true);
    }

    [RelayCommand]
    private async Task ExtendAsync(string? minutes)
    {
        if (_services.Session.EmployeeId is null || _resource.SessionId is null)
        {
            return;
        }

        var additional = Fmt.ParseInt(minutes);
        if (additional <= 0)
        {
            return;
        }

        var confirmed = await _ui.ConfirmAsync(
            "Añadir tiempo",
            $"¿Agregar {additional} min a {Name}?\n\nSe cobrará el tiempo adicional según la tarifa.",
            "Sí, confirmar");
        if (!confirmed)
        {
            return;
        }

        var result = await _services.Central.ExtendSessionAsync(
            new ExtendSessionRequest(
                _resource.SessionId.Value,
                additional,
                SelectedPayment.Value),
            _services.Session.EmployeeId.Value);

        if (!result.Success)
        {
            Fail(result.Message);
            return;
        }

        _plannedMinutes += additional;
        _plannedEnd = (_plannedEnd ?? DateTimeOffset.UtcNow).AddMinutes(additional);
        _prepaidAmount = BillingCalculator.CalculateForMinutes(_plannedMinutes, _rate).Amount;

        OnPropertyChanged(nameof(PlannedText));
        StatusMessage = result.Message;
        HasError = false;
        Tick();
    }

    [RelayCommand]
    private async Task ToggleMaintenanceAsync()
    {
        if (_services.Session.EmployeeId is null)
        {
            return;
        }

        var unlock = !IsMaintenance;
        var result = await _services.Central.SetMaintenanceAsync(
            _resource.Id,
            unlock,
            _services.Session.EmployeeId.Value);

        if (!result.Success)
        {
            Fail(result.Message);
            return;
        }

        await _ui.MessageAsync("Mantenimiento", result.Message);
        CloseRequested?.Invoke(true);
    }

    [RelayCommand]
    private async Task RestartAsync()
    {
        if (_services.Session.EmployeeId is null)
        {
            return;
        }

        if (!await _ui.ConfirmAsync(
                "Reiniciar equipo",
                $"Se reiniciará {_resource.Name}. Al volver arrancará bloqueada y se reconectará a la central. ¿Continuar?",
                "Reiniciar"))
        {
            return;
        }

        var result = await _services.Central.RestartAgentAsync(
            _resource.Id,
            _services.Session.EmployeeId.Value);

        if (!result.Success)
        {
            Fail(result.Message);
            return;
        }

        await _ui.MessageAsync("Reinicio enviado", result.Message);
        CloseRequested?.Invoke(true);
    }

    [RelayCommand]
    private async Task ShutdownAsync()
    {
        if (_services.Session.EmployeeId is null)
        {
            return;
        }

        if (!await _ui.ConfirmAsync(
                "Apagar equipo",
                $"Se apagará {_resource.Name}. ¿Continuar?",
                "Apagar"))
        {
            return;
        }

        var result = await _services.Central.ShutdownAgentAsync(
            _resource.Id,
            _services.Session.EmployeeId.Value);

        if (!result.Success)
        {
            Fail(result.Message);
            return;
        }

        await _ui.MessageAsync("Apagado enviado", result.Message);
        CloseRequested?.Invoke(true);
    }

    [RelayCommand]
    private async Task SuspendAsync()
    {
        if (_services.Session.EmployeeId is null)
        {
            return;
        }

        if (!await _ui.ConfirmAsync(
                "Suspender equipo",
                $"Se suspenderá {_resource.Name}. Despiértala con el mouse o el teclado y el agente volverá a conectarse. ¿Continuar?",
                "Suspender"))
        {
            return;
        }

        var result = await _services.Central.SuspendAgentAsync(
            _resource.Id,
            _services.Session.EmployeeId.Value);

        if (!result.Success)
        {
            Fail(result.Message);
            return;
        }

        await _ui.MessageAsync("Suspensión enviada", result.Message);
        CloseRequested?.Invoke(true);
    }

    [RelayCommand]
    private async Task CancelSessionAsync()
    {
        if (_services.Session.EmployeeId is null || _resource.SessionId is null)
        {
            return;
        }

        if (!await _ui.ConfirmAsync(
                "Cancelar sesión",
                "Se anularán los cobros de esta sesión. Solo se puede cancelar dentro de los primeros 5 minutos. ¿Continuar?",
                "Cancelar sesión"))
        {
            return;
        }

        var result = await _services.Central.CancelSessionAsync(
            _resource.SessionId.Value,
            _services.Session.EmployeeId.Value,
            "Cancelada antes de los 5 minutos");

        if (!result.Success)
        {
            Fail(result.Message);
            return;
        }

        await _ui.MessageAsync("Sesión cancelada", result.Message);
        CloseRequested?.Invoke(true);
    }

    [RelayCommand]
    private async Task MonitorAsync()
    {
        if (!CanMonitor)
        {
            Fail("El agente de esta PC no está conectado.");
            return;
        }

        await _ui.OpenScreenMonitorAsync(_resource);
    }

    [RelayCommand]
    private async Task MoveAsync()
    {
        if (!CanMove)
        {
            Fail("Esta máquina no tiene una sesión activa para mover.");
            return;
        }

        if (IsPc && !_resource.AgentOnline)
        {
            Fail("El agente de esta PC no está conectado.");
            return;
        }

        if (!await _ui.OpenMoveSessionAsync(_resource))
        {
            return;
        }

        CloseRequested?.Invoke(true);
    }

    [RelayCommand]
    private void Close() => CloseRequested?.Invoke(false);

    private void Fail(string message)
    {
        StatusMessage = message;
        HasError = true;
    }
}

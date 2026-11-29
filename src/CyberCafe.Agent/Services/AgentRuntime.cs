using System.Diagnostics;
using System.Globalization;
using System.Net.Http.Json;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CyberCafe.Contracts;
using CyberCafe.Domain.Billing;
using Microsoft.AspNetCore.SignalR.Client;

namespace CyberCafe.Agent.Services;

/// <summary>
/// Mantiene la conexión con la central y el estado visual del equipo.
/// Si la central desaparece, conserva la sesión local y su cuenta regresiva.
/// </summary>
public sealed class AgentRuntime : ObservableObject, IAsyncDisposable
{
    private static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("es-BO");
    private const string DefaultLogoResource = "CyberCafe.Agent.Assets.logo-zona-gamer.png";
    private static readonly HttpClient ScreenHttpClient = new() { Timeout = TimeSpan.FromSeconds(10) };

    /// <summary>
    /// Logo Zona Gamer incluido en el propio agente. Se usa si no hay logo cacheado
    /// o si la central no responde, para que nunca aparezca el monograma CC.
    /// </summary>
    private static readonly Lazy<AgentLogoData> FallbackLogo = new(LoadFallbackLogo);

    private readonly AgentConfigStore _store;
    private readonly AgentLogoStore _logos;
    private readonly ScreenCaptureService _capture;
    private readonly DispatcherTimer _timer;

    private AgentConfig _config;
    private CancellationTokenSource? _cts;
    private Task? _loop;
    private CancellationTokenSource? _monitorCts;
    private Task? _monitorLoop;
    private HubConnection? _connection;
    private bool _started;
    private bool _monitoring;
    private bool _disposed;

    private AgentRuntimeState _state = AgentRuntimeState.Locked;
    private bool _isOnline;
    private string _message = string.Empty;
    private string _resourceName = string.Empty;
    private int? _sessionId;
    private DateTimeOffset? _sessionStartedAt;
    private DateTimeOffset? _sessionEndsAt;
    private int? _plannedMinutes;
    private decimal _prepaidAmount;
    private BillingSnapshot _billingSnapshot;
    private DateTimeOffset? _maintenanceUntil;
    private Bitmap? _logo;
    private MemoryStream? _logoStream;
    private string? _logoPath;
    private DateTimeOffset _lastLogoRefresh = DateTimeOffset.MinValue;

    public AgentRuntime(
        AgentConfigStore store,
        AgentConfig config,
        AgentLogoStore? logoStore = null)
    {
        _store = store;
        _config = config;
        _logos = logoStore ?? new AgentLogoStore(store);
        _capture = new ScreenCaptureService();

        RestoreState();
        var cached = _logos.GetCached();
        SetLogo(cached.Bytes is { Length: > 0 } ? cached : FallbackLogo.Value);

        _timer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(1),
        };
        _timer.Tick += (_, _) => OnTick();

        UpdateClock();
    }

    public AgentConfig Config => _config;

    public string ResourceCode => _config.ResourceCode;
    public string ResourceName => string.IsNullOrWhiteSpace(_resourceName) ? _config.ResourceCode : _resourceName;
    public string MachineName => _config.MachineName;
    public string ServerText => $"{_config.ServerHost}:{_config.ServerPort}";
    public string ConfigSummary => $"{_config.ResourceCode} · {ServerText}";

    /// <summary>Logo Zona Gamer: el de la central o el incluido en el agente.</summary>
    public Bitmap? LogoImage => _logo;

    /// <summary>True cuando hay logo; siempre es true porque hay un logo fijo incluido.</summary>
    public bool HasLogo => _logo is not null;

    public AgentRuntimeState State => _state;
    public bool IsOnline => _isOnline;
    public bool IsLocked => _state == AgentRuntimeState.Locked;
    public bool IsInSession => _state == AgentRuntimeState.InSession;
    public bool IsMaintenance => _state == AgentRuntimeState.Maintenance;
    /// <summary>El panel del reloj solo se muestra con sesión o mantenimiento.</summary>
    public bool ShowCountdownPanel => !IsLocked;
    public bool ShowMaintenanceButton => IsLocked;
    public bool ShowOfflineHint => !IsOnline;

    public string StatusTitle => _state switch
    {
        AgentRuntimeState.InSession => "SESIÓN ACTIVA",
        AgentRuntimeState.Maintenance => "MANTENIMIENTO",
        _ => "EQUIPO BLOQUEADO",
    };

    public string StatusDetail
    {
        get
        {
            if (IsMaintenance)
            {
                return "El equipo está libre para mantenimiento. Se bloqueará solo al terminar el tiempo autorizado.";
            }

            if (IsInSession)
            {
                return string.IsNullOrWhiteSpace(_message) ? "Disfruta tu sesión." : _message;
            }

            if (!IsOnline)
            {
                return "Sin conexión con la central. Pide al encargado que revise la red; el equipo sigue bloqueado.";
            }

            return string.IsNullOrWhiteSpace(_message)
                ? "Pide al encargado que habilite tu tiempo."
                : _message;
        }
    }

    public IBrush AccentBrush => _state switch
    {
        AgentRuntimeState.InSession => Palette.Accent,
        AgentRuntimeState.Maintenance => Palette.Purple,
        _ => Palette.Slate,
    };

    public IBrush OfflineBrush => IsOnline ? Palette.Success : Palette.Warning;

    public string ConnectionText => IsOnline
        ? $"Conectado a la central · {ServerText}"
        : $"Reconectando con la central · {ServerText}";

    public string CountdownLabel => _state switch
    {
        AgentRuntimeState.InSession when _sessionEndsAt is not null => "Tiempo restante",
        AgentRuntimeState.InSession => "Sesión libre",
        AgentRuntimeState.Maintenance => "Mantenimiento restante",
        _ => "Equipo bloqueado",
    };

    public string CountdownText
    {
        get
        {
            if (_state == AgentRuntimeState.InSession && _sessionEndsAt is not null)
            {
                return FormatRemaining(_sessionEndsAt.Value - DateTimeOffset.UtcNow);
            }

            if (_state == AgentRuntimeState.InSession)
            {
                return "LIBRE";
            }

            if (_state == AgentRuntimeState.Maintenance)
            {
                return _maintenanceUntil is null
                    ? "30:00"
                    : FormatRemaining(_maintenanceUntil.Value - DateTimeOffset.UtcNow);
            }

            return "—";
        }
    }

    public string SessionDetail
    {
        get
        {
            if (!IsInSession)
            {
                return string.Empty;
            }

            var prepaid = _prepaidAmount > 0
                ? $"Prepago {_prepaidAmount.ToString("0.00", Culture)} Bs"
                : "Cobro al finalizar";

            return _plannedMinutes is null
                ? prepaid
                : $"{_plannedMinutes} min · {prepaid}";
        }
    }

    /// <summary>Hora local en la que empezó la sesión actual.</summary>
    public string StartedAtText
        => _sessionStartedAt?.ToLocalTime().ToString("HH:mm", Culture) ?? "—";

    /// <summary>Cronómetro en vivo: tiempo transcurrido desde el inicio de la sesión.</summary>
    public string ElapsedText
    {
        get
        {
            if (!IsInSession || _sessionStartedAt is null)
            {
                return "—";
            }

            var elapsed = DateTimeOffset.UtcNow - _sessionStartedAt.Value;
            if (elapsed < TimeSpan.Zero)
            {
                elapsed = TimeSpan.Zero;
            }

            return $"{(int)elapsed.TotalHours:00}:{elapsed.Minutes:00}:{elapsed.Seconds:00}";
        }
    }

    /// <summary>Monto que ve el cliente en la miniventana de la bandeja.</summary>
    public string AmountText
    {
        get
        {
            if (!IsInSession)
            {
                return "—";
            }

            if (_prepaidAmount > 0)
            {
                var extra = CurrentCharge() - _prepaidAmount;
                return extra > 0.005m
                    ? $"{Money(_prepaidAmount)} pagados · {Money(extra)} extra"
                    : $"{Money(_prepaidAmount)} pagados";
            }

            if (_billingSnapshot.PricePerHour > 0 && _sessionStartedAt is not null)
            {
                return $"{Money(CurrentCharge())} a pagar";
            }

            return "Cobro al finalizar";
        }
    }

    /// <summary>Texto que se muestra al pasar el ratón por el icono de la bandeja.</summary>
    public string TrayToolTip => IsInSession
        ? $"{ResourceCode} · {CountdownText} · {ElapsedText} transcurrido · {AmountText}"
        : $"{ResourceCode} · {StatusTitle}";

    private decimal CurrentCharge()
    {
        if (_sessionStartedAt is null || _billingSnapshot.PricePerHour <= 0)
        {
            return 0m;
        }

        return BillingCalculator.Calculate(
            _sessionStartedAt.Value,
            DateTimeOffset.UtcNow,
            _billingSnapshot).Amount;
    }

    private string Money(decimal value) => $"Bs {value.ToString("0.00", Culture)}";

    public string ClockText { get; private set; } = string.Empty;
    public string DateText { get; private set; } = string.Empty;

    public void Start()
    {
        if (_started || _disposed)
        {
            return;
        }

        _started = true;
        _cts = new CancellationTokenSource();
        _timer.Start();
        _loop = Task.Run(() => LoopAsync(_cts.Token));
    }

    public async Task StopAsync()
    {
        _timer.Stop();
        _started = false;
        await StopScreenMonitorAsync();

        var cts = _cts;
        _cts = null;

        if (cts is not null)
        {
            await cts.CancelAsync();
        }

        if (_loop is not null)
        {
            try
            {
                await _loop;
            }
            catch (OperationCanceledException)
            {
                // Esperado al cerrar.
            }
        }

        _loop = null;
        cts?.Dispose();
        await DisposeConnectionAsync();
    }

    public async Task ReconfigureAsync(AgentConfig config)
    {
        await StopAsync();

        _config = config;
        _store.SaveConfig(config);
        _store.ClearState();
        _logos.Clear();
        SetLogo(FallbackLogo.Value);

        _isOnline = false;
        SetLocked("Equipo bloqueado. Pide al encargado que habilite tu tiempo.");
        NotifyAll();

        Start();
    }

    public async Task<OperationResult> RequestMaintenanceAsync(string password)
    {
        var connection = _connection;
        if (connection is null || connection.State != HubConnectionState.Connected)
        {
            return OperationResult.Fail("Sin conexión con la central. No se puede autorizar el mantenimiento ahora.");
        }

        try
        {
            var response = await connection.InvokeAsync<MaintenanceUnlockResponse>(
                AgentHubMethods.RequestMaintenanceUnlock,
                new MaintenanceUnlockRequest(_config.ResourceCode, password));

            return new OperationResult(response.Success, response.Message);
        }
        catch (Exception ex)
        {
            return OperationResult.Fail($"No se pudo hablar con la central: {ex.Message}");
        }
    }

    public async Task<OperationResult> EndMaintenanceAsync(string password)
    {
        var connection = _connection;
        if (connection is null || connection.State != HubConnectionState.Connected)
        {
            return OperationResult.Fail("Sin conexión con la central. No se puede terminar el mantenimiento ahora.");
        }

        try
        {
            return await connection.InvokeAsync<OperationResult>(
                AgentHubMethods.RequestMaintenanceLock,
                new MaintenanceLockRequest(_config.ResourceCode, password));
        }
        catch (Exception ex)
        {
            return OperationResult.Fail($"No se pudo hablar con la central: {ex.Message}");
        }
    }

    public async Task<OperationResult> VerifyOwnerAsync(string password)
    {
        var connection = _connection;
        if (connection is null || connection.State != HubConnectionState.Connected)
        {
            return OperationResult.Fail("Sin conexión con la central.");
        }

        try
        {
            return await connection.InvokeAsync<OperationResult>(
                AgentHubMethods.VerifyOwnerPassword,
                new OwnerPasswordCheck(password));
        }
        catch (Exception ex)
        {
            return OperationResult.Fail($"No se pudo verificar la clave: {ex.Message}");
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        await StopAsync();
        _logo?.Dispose();
        _logo = null;
        _logoStream?.Dispose();
        _logoStream = null;
    }

    private async Task LoopAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                if (_connection is null)
                {
                    var connection = BuildConnection();
                    await connection.StartAsync(token);
                    _connection = connection;

                    var result = await connection.InvokeAsync<AgentRegistrationResult>(
                        AgentHubMethods.Register,
                        BuildRegistration(),
                        token);

                    Post(() => HandleRegistration(result));
                    await RefreshLogoAsync(token);

                    if (!result.Success)
                    {
                        await DisposeConnectionAsync();
                        await Task.Delay(TimeSpan.FromSeconds(15), token);
                        continue;
                    }
                }

                await _connection!.InvokeAsync(AgentHubMethods.Heartbeat, BuildHeartbeat(), token);

                if (DateTimeOffset.UtcNow - _lastLogoRefresh >= TimeSpan.FromMinutes(1))
                {
                    await RefreshLogoAsync(token);
                }

                await Task.Delay(
                    TimeSpan.FromSeconds(AgentDefaults.HeartbeatSeconds),
                    token);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                await DisposeConnectionAsync();
                Post(() => SetOffline(ex.Message));

                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(5), token);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }
    }

    private HubConnection BuildConnection()
    {
        var connection = new HubConnectionBuilder()
            .WithUrl($"{_config.BaseUrl}{AgentHubMethods.Route}")
            .Build();

        connection.On<AgentCommand>(
            AgentHubMethods.ReceiveCommand,
            command => Post(() => ApplyCommand(command)));

        return connection;
    }

    private AgentRegistration BuildRegistration() => new(
        _config.ResourceCode,
        _config.AgentKey,
        _config.MachineName,
        null,
        typeof(AgentRuntime).Assembly.GetName().Version?.ToString() ?? "1.0",
        Environment.OSVersion.ToString());

    private AgentHeartbeat BuildHeartbeat()
    {
        int? remaining = null;
        if (_sessionEndsAt is not null)
        {
            remaining = Math.Max(
                0,
                (int)Math.Ceiling((_sessionEndsAt.Value - DateTimeOffset.UtcNow).TotalSeconds));
        }

        return new AgentHeartbeat(
            _config.ResourceCode,
            _state,
            _sessionId,
            remaining,
            DateTimeOffset.UtcNow);
    }

    private void HandleRegistration(AgentRegistrationResult result)
    {
        if (!result.Success)
        {
            _isOnline = false;
            _message = result.Message;
            NotifyAll();
            return;
        }

        _isOnline = true;
        if (!string.IsNullOrWhiteSpace(result.ResourceName))
        {
            _resourceName = result.ResourceName;
        }

        NotifyAll();
    }

    private void ApplyCommand(AgentCommand command)
    {
        switch (command.Type)
        {
            case AgentCommandType.Lock:
                SetLocked(command.Message);
                break;

            case AgentCommandType.StartSession:
                _state = AgentRuntimeState.InSession;
                _sessionId = command.SessionId;
                _sessionEndsAt = command.EndsAtUtc;
                _plannedMinutes = command.PlannedMinutes;
                _prepaidAmount = command.PrepaidAmount;
                _sessionStartedAt = command.StartedAtUtc ?? _sessionStartedAt ?? DateTimeOffset.UtcNow;
                _billingSnapshot = new BillingSnapshot(
                    command.PricePerHour,
                    command.MinimumMinutes,
                    command.BillingIncrementMinutes,
                    command.GraceMinutes);
                _maintenanceUntil = null;
                _message = command.Message;
                if (!string.IsNullOrWhiteSpace(command.ResourceName))
                {
                    _resourceName = command.ResourceName;
                }

                break;

            case AgentCommandType.ExtendSession:
                _state = AgentRuntimeState.InSession;
                _sessionEndsAt = command.EndsAtUtc ?? _sessionEndsAt;
                _plannedMinutes = command.PlannedMinutes ?? _plannedMinutes;
                _prepaidAmount = command.PrepaidAmount;
                _sessionStartedAt = command.StartedAtUtc ?? _sessionStartedAt;
                if (command.PricePerHour > 0)
                {
                    _billingSnapshot = new BillingSnapshot(
                        command.PricePerHour,
                        command.MinimumMinutes,
                        command.BillingIncrementMinutes,
                        command.GraceMinutes);
                }

                _message = command.Message;
                break;

            case AgentCommandType.MaintenanceUnlock:
                _state = AgentRuntimeState.Maintenance;
                _maintenanceUntil = DateTimeOffset.UtcNow.AddMinutes(
                    command.MaintenanceMinutes ?? AgentDefaults.MaintenanceMinutes);
                _sessionId = null;
                _sessionEndsAt = null;
                _plannedMinutes = null;
                _prepaidAmount = 0;
                _message = command.Message;
                break;

            case AgentCommandType.MaintenanceLock:
                SetLocked(command.Message);
                break;

            case AgentCommandType.ShowMessage:
                _message = command.Message;
                break;

            case AgentCommandType.StartMonitoring:
                StartScreenMonitor();
                break;

            case AgentCommandType.StopMonitoring:
                StopScreenMonitor();
                break;

            case AgentCommandType.Restart:
                StopScreenMonitor();
                _message = string.IsNullOrWhiteSpace(command.Message)
                    ? "Reiniciando el equipo…"
                    : command.Message;
                NotifyAll();
                Persist();
                ExecutePowerCommand(restart: true);
                return;

            case AgentCommandType.Shutdown:
                StopScreenMonitor();
                _message = string.IsNullOrWhiteSpace(command.Message)
                    ? "Apagando el equipo…"
                    : command.Message;
                NotifyAll();
                Persist();
                ExecutePowerCommand(restart: false);
                return;

            case AgentCommandType.Suspend:
                StopScreenMonitor();
                _message = string.IsNullOrWhiteSpace(command.Message)
                    ? "Suspendiendo el equipo…"
                    : command.Message;
                NotifyAll();
                Persist();
                ExecuteSuspendCommand();
                return;
        }

        NotifyAll();
        Persist();
    }

    private void StartScreenMonitor()
    {
        if (_monitoring)
        {
            return;
        }

        _monitoring = true;
        _monitorCts = CancellationTokenSource.CreateLinkedTokenSource(
            _cts?.Token ?? CancellationToken.None);
        _monitorLoop = Task.Run(() => MonitorLoopAsync(_monitorCts.Token));
    }

    private void StopScreenMonitor()
    {
        if (!_monitoring)
        {
            return;
        }

        _monitoring = false;
        _monitorCts?.Cancel();
    }

    private async Task StopScreenMonitorAsync()
    {
        StopScreenMonitor();

        if (_monitorLoop is not null)
        {
            try
            {
                await _monitorLoop;
            }
            catch (OperationCanceledException)
            {
                // Esperado al detener el monitoreo.
            }
        }

        _monitorLoop = null;
        _monitorCts?.Dispose();
        _monitorCts = null;
    }

    private async Task MonitorLoopAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested && _monitoring)
        {
            try
            {
                var capture = _capture.Capture();
                if (capture is not null)
                {
                    var upload = new AgentScreenFrameUpload(
                        _config.ResourceCode,
                        _config.AgentKey,
                        capture.Png,
                        DateTimeOffset.UtcNow,
                        capture.ForegroundProcess,
                        capture.WindowTitle);

                    using var response = await ScreenHttpClient.PostAsJsonAsync(
                        $"{_config.BaseUrl}{AgentRoutes.ScreenFrame}",
                        upload,
                        token);
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch
            {
                // Si la red falla, se reintenta en el próximo intervalo.
            }

            try
            {
                await Task.Delay(
                    TimeSpan.FromSeconds(AgentDefaults.ScreenFrameSeconds),
                    token);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private void SetLocked(string message)
    {
        StopScreenMonitor();
        _state = AgentRuntimeState.Locked;
        _sessionId = null;
        _sessionStartedAt = null;
        _sessionEndsAt = null;
        _plannedMinutes = null;
        _prepaidAmount = 0;
        _billingSnapshot = default;
        _maintenanceUntil = null;
        _message = message;
    }

    private void SetOffline(string reason)
    {
        _isOnline = false;
        NotifyAll();

        if (IsLocked && !string.IsNullOrWhiteSpace(reason))
        {
            // El detalle de la razón real queda en el archivo de estado, no en pantalla.
            _message = string.Empty;
        }
    }

    private async Task RefreshLogoAsync(CancellationToken token)
    {
        _lastLogoRefresh = DateTimeOffset.UtcNow;
        try
        {
            var logo = await _logos.RefreshAsync(_config, token);
            Post(() => SetLogo(logo.Bytes is { Length: > 0 } ? logo : FallbackLogo.Value));
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // Apagando el agente.
        }
        catch
        {
            // Si la central no responde se conserva el logo ya descargado; si no
            // hay ninguno, queda el logo fijo incluido en el agente.
            if (_logo is null)
            {
                Post(() => SetLogo(FallbackLogo.Value));
            }
        }
    }

    private static AgentLogoData LoadFallbackLogo()
    {
        try
        {
            using var stream = typeof(AgentRuntime).Assembly
                .GetManifestResourceStream(DefaultLogoResource);
            if (stream is null)
            {
                return AgentLogoData.None;
            }

            using var memory = new MemoryStream();
            stream.CopyTo(memory);
            return new AgentLogoData("recurso:logo-zona-gamer.png", memory.ToArray());
        }
        catch
        {
            return AgentLogoData.None;
        }
    }

    private void SetLogo(AgentLogoData logo)
    {
        if (_logo is not null &&
            logo.Bytes is not null &&
            string.Equals(_logoPath, logo.Path, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _logo?.Dispose();
        _logoStream?.Dispose();
        _logo = null;
        _logoStream = null;
        _logoPath = null;

        if (logo.Bytes is { Length: > 0 })
        {
            try
            {
                var stream = new MemoryStream(logo.Bytes, writable: false);
                _logo = new Bitmap(stream);
                _logoStream = stream;
                _logoPath = logo.Path;
            }
            catch
            {
                // Un logo dañado no debe romper la pantalla de bloqueo.
                _logoStream?.Dispose();
                _logoStream = null;
            }
        }

        OnPropertyChanged(nameof(LogoImage));
        OnPropertyChanged(nameof(HasLogo));
    }

    private void OnTick()
    {
        UpdateClock();
        OnPropertyChanged(nameof(ClockText));
        OnPropertyChanged(nameof(DateText));
        OnPropertyChanged(nameof(CountdownText));
        OnPropertyChanged(nameof(StartedAtText));
        OnPropertyChanged(nameof(ElapsedText));
        OnPropertyChanged(nameof(AmountText));
        OnPropertyChanged(nameof(TrayToolTip));

        var now = DateTimeOffset.UtcNow;

        if (_state == AgentRuntimeState.InSession &&
            _sessionEndsAt is not null &&
            now >= _sessionEndsAt.Value)
        {
            var endedSession = _sessionId;
            SetLocked("El tiempo prepago terminó. Pide al encargado una extensión.");
            NotifyAll();
            Persist();
            _ = ReportEventAsync(endedSession, "prepaid-ended");
            return;
        }

        if (_state == AgentRuntimeState.Maintenance &&
            _maintenanceUntil is not null &&
            now >= _maintenanceUntil.Value)
        {
            SetLocked("Terminó el tiempo de mantenimiento. Equipo bloqueado.");
            NotifyAll();
            Persist();
        }
    }

    private async Task ReportEventAsync(int? sessionId, string eventType)
    {
        var connection = _connection;
        if (connection is null || connection.State != HubConnectionState.Connected)
        {
            return;
        }

        try
        {
            await connection.InvokeAsync(
                AgentHubMethods.ReportEvent,
                new AgentSessionEvent(
                    _config.ResourceCode,
                    sessionId,
                    eventType,
                    DateTimeOffset.UtcNow,
                    _message));
        }
        catch
        {
            // Si falla, la central corregirá el estado en la próxima conexión.
        }
    }

    private void RestoreState()
    {
        var saved = _store.LoadState();
        if (saved is null || saved.ResourceCode != _config.ResourceCode)
        {
            SetLocked("Equipo bloqueado. Pide al encargado que habilite tu tiempo.");
            return;
        }

        if (saved.State == AgentRuntimeState.InSession)
        {
            if (saved.SessionEndsAt is not null && saved.SessionEndsAt.Value <= DateTimeOffset.UtcNow)
            {
                SetLocked("El tiempo prepago terminó mientras el equipo estaba apagado.");
                return;
            }

            _state = AgentRuntimeState.InSession;
            _sessionId = saved.SessionId;
            _sessionStartedAt = saved.SessionStartedAt;
            _sessionEndsAt = saved.SessionEndsAt;
            _plannedMinutes = saved.PlannedMinutes;
            _prepaidAmount = saved.PrepaidAmount;
            _billingSnapshot = new BillingSnapshot(
                saved.PricePerHour,
                saved.MinimumMinutes,
                saved.BillingIncrementMinutes,
                saved.GraceMinutes);
            _resourceName = saved.ResourceName;
            _message = saved.Message;
            return;
        }

        // El mantenimiento no se restaura: al reiniciar el equipo vuelve bloqueado.
        SetLocked("Equipo bloqueado. Pide al encargado que habilite tu tiempo.");
    }

    private void Persist()
    {
        _store.SaveState(new AgentPersistedState
        {
            ResourceCode = _config.ResourceCode,
            State = _state,
            SessionId = _sessionId,
            SessionStartedAt = _sessionStartedAt,
            SessionEndsAt = _sessionEndsAt,
            PlannedMinutes = _plannedMinutes,
            PrepaidAmount = _prepaidAmount,
            PricePerHour = _billingSnapshot.PricePerHour,
            MinimumMinutes = _billingSnapshot.MinimumMinutes,
            BillingIncrementMinutes = _billingSnapshot.BillingIncrementMinutes,
            GraceMinutes = _billingSnapshot.GraceMinutes,
            Message = _message,
            ResourceName = _resourceName,
        });
    }

    private void ExecutePowerCommand(bool restart)
    {
        if (!OperatingSystem.IsWindows())
        {
            _message = restart
                ? "La orden de reinicio solo se ejecuta en Windows."
                : "La orden de apagado solo se ejecuta en Windows.";
            NotifyAll();
            return;
        }

        try
        {
            var arguments = restart
                ? "/r /t 5 /c \"CyberCafe: reinicio solicitado desde la central\""
                : "/s /t 5 /c \"CyberCafe: apagado solicitado desde la central\"";

            Process.Start(new ProcessStartInfo("shutdown", arguments)
            {
                CreateNoWindow = true,
                UseShellExecute = false,
            });
        }
        catch (Exception ex)
        {
            _message = $"No se pudo ejecutar la orden: {ex.Message}";
            NotifyAll();
        }
    }

    private void ExecuteSuspendCommand()
    {
        if (!OperatingSystem.IsWindows())
        {
            _message = "La orden de suspensión solo se ejecuta en Windows.";
            NotifyAll();
            return;
        }

        try
        {
            // Hibernate=0 (suspender a RAM), Force=1, DisableWakeEvent=0.
            Process.Start(new ProcessStartInfo("rundll32.exe", "powrprof.dll,SetSuspendState 0,1,0")
            {
                CreateNoWindow = true,
                UseShellExecute = false,
            });
        }
        catch (Exception ex)
        {
            _message = $"No se pudo suspender el equipo: {ex.Message}";
            NotifyAll();
        }
    }

    private void UpdateClock()
    {
        var now = DateTime.Now;
        ClockText = now.ToString("HH:mm:ss", Culture);
        DateText = now.ToString("dddd d 'de' MMMM 'de' yyyy", Culture);
    }

    private static string FormatRemaining(TimeSpan span)
    {
        if (span <= TimeSpan.Zero)
        {
            return "00:00";
        }

        return span.TotalHours >= 1
            ? $"{(int)span.TotalHours:00}:{span.Minutes:00}:{span.Seconds:00}"
            : $"{span.Minutes:00}:{span.Seconds:00}";
    }

    private async Task DisposeConnectionAsync()
    {
        var connection = _connection;
        _connection = null;

        if (connection is null)
        {
            return;
        }

        try
        {
            await connection.DisposeAsync();
        }
        catch
        {
            // La conexión ya estaba rota.
        }
    }

    private void NotifyAll() => OnPropertyChanged(string.Empty);

    private static void Post(Action action)
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            action();
        }
        else
        {
            Dispatcher.UIThread.Post(action);
        }
    }

    private static class Palette
    {
        public static readonly IBrush Accent = new SolidColorBrush(Color.Parse("#22D3EE"));
        public static readonly IBrush Purple = new SolidColorBrush(Color.Parse("#A78BFA"));
        public static readonly IBrush Slate = new SolidColorBrush(Color.Parse("#94A3B8"));
        public static readonly IBrush Success = new SolidColorBrush(Color.Parse("#22C55E"));
        public static readonly IBrush Warning = new SolidColorBrush(Color.Parse("#F59E0B"));
    }
}

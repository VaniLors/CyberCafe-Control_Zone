using System.IO;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CyberCafe.Contracts;
using CyberCafe.Desktop.Services;

namespace CyberCafe.Desktop.ViewModels;

/// <summary>
/// Muestra el último fotograma enviado por el agente y permite marcar
/// actividades que el encargado quiera dejar registradas.
/// </summary>
public partial class ScreenMonitorViewModel : ObservableObject
{
    private readonly AppServices _services;
    private readonly UiService _ui;
    private readonly ResourceView _resource;
    private Bitmap? _screenImage;
    private DateTimeOffset _lastImageAt = DateTimeOffset.MinValue;

    public ScreenMonitorViewModel(AppServices services, UiService ui, ResourceView resource)
    {
        _services = services;
        _ui = ui;
        _resource = resource;
    }

    public event Action<bool>? CloseRequested;

    public string Title => $"Pantalla de {_resource.Name}";
    public string Subtitle => $"{_resource.Code} · monitoreo en vivo";

    public Bitmap? ScreenImage
    {
        get => _screenImage;
        private set
        {
            if (ReferenceEquals(_screenImage, value))
            {
                return;
            }

            _screenImage = value;
            OnPropertyChanged(nameof(ScreenImage));
            OnPropertyChanged(nameof(HasImage));
        }
    }

    public bool HasImage => ScreenImage is not null;

    [ObservableProperty]
    private bool _isMonitoring;

    [ObservableProperty]
    private string _statusText = "Monitoreo detenido.";

    [ObservableProperty]
    private string _activityText = "Sin avisos de actividad.";

    [ObservableProperty]
    private bool _isSuspicious;

    [ObservableProperty]
    private string _lastSeenText = "Sin imagen todavía";

    public bool CanStart => !IsMonitoring;
    public bool CanStop => IsMonitoring;

    partial void OnIsMonitoringChanged(bool value)
    {
        OnPropertyChanged(nameof(CanStart));
        OnPropertyChanged(nameof(CanStop));
    }

    /// <summary>Lo llama el timer de la ventana desde el hilo de interfaz.</summary>
    public void Refresh()
    {
        var frame = _services.Host.ScreenMonitor.Get(_resource.Id);
        if (frame is null)
        {
            ReplaceImage(null);
            _lastImageAt = DateTimeOffset.MinValue;
            LastSeenText = "Sin imagen todavía";
            if (IsMonitoring)
            {
                StatusText = "Esperando el primer fotograma del agente…";
            }

            return;
        }

        if (frame.CapturedAtUtc != _lastImageAt)
        {
            ReplaceImage(frame.Png);
            _lastImageAt = frame.CapturedAtUtc;
        }

        var age = DateTimeOffset.UtcNow - frame.CapturedAtUtc;
        LastSeenText = age < TimeSpan.FromSeconds(10)
            ? $"Actualizado hace {(int)age.TotalSeconds} s"
            : $"Última imagen hace {Math.Max(1, (int)age.TotalSeconds)} s";

        IsSuspicious = frame.Suspicious;
        ActivityText = frame.Suspicious
            ? $"Revisar: {frame.ForegroundProcess} · {frame.WindowTitle}"
            : string.IsNullOrWhiteSpace(frame.ForegroundProcess)
                ? "Sin avisos de actividad."
                : $"Aplicación actual: {frame.ForegroundProcess}";

        StatusText = IsMonitoring && age < TimeSpan.FromSeconds(10)
            ? "Monitoreando en vivo."
            : "Sin señal reciente. Revisa la conexión con esa PC.";
    }

    [RelayCommand]
    private async Task StartAsync()
    {
        var employeeId = _services.Session.EmployeeId;
        if (employeeId is null)
        {
            StatusText = "No hay una persona de turno válida.";
            return;
        }

        var result = await _services.Central.SetScreenMonitoringAsync(
            _resource.Id,
            true,
            employeeId.Value);

        StatusText = result.Message;
        if (result.Success)
        {
            IsMonitoring = true;
        }
    }

    [RelayCommand]
    private async Task StopAsync()
    {
        var employeeId = _services.Session.EmployeeId;
        if (employeeId is null)
        {
            return;
        }

        var result = await _services.Central.SetScreenMonitoringAsync(
            _resource.Id,
            false,
            employeeId.Value);

        StatusText = result.Message;
        if (result.Success)
        {
            IsMonitoring = false;
            IsSuspicious = false;
            ActivityText = "Monitoreo detenido.";
            LastSeenText = "Sin imagen reciente";
            _lastImageAt = DateTimeOffset.MinValue;
        }
    }

    [RelayCommand]
    private async Task ReportAsync()
    {
        var employeeId = _services.Session.EmployeeId;
        if (employeeId is null || !IsMonitoring)
        {
            return;
        }

        if (!await _ui.ConfirmAsync(
                "Marcar actividad",
                "¿Dejar registrado en el historial que esta pantalla requiere revisión?",
                "Registrar"))
        {
            return;
        }

        var detail = IsSuspicious
            ? $"{ActivityText} · marcado por el encargado"
            : "Actividad marcada por el encargado al revisar la pantalla";

        var result = await _services.Central.ReportActivityAsync(
            _resource.Id,
            employeeId.Value,
            detail);

        StatusText = result.Message;
    }

    [RelayCommand]
    private void Close()
    {
        if (IsMonitoring)
        {
            _ = StopAsync();
        }

        CloseRequested?.Invoke(false);
    }

    private void ReplaceImage(byte[]? png)
    {
        if (png is { Length: > 0 })
        {
            using var stream = new MemoryStream(png);
            var next = new Bitmap(stream);
            var previous = ScreenImage;
            ScreenImage = next;
            previous?.Dispose();
        }
        else
        {
            var previous = ScreenImage;
            ScreenImage = null;
            previous?.Dispose();
        }
    }
}

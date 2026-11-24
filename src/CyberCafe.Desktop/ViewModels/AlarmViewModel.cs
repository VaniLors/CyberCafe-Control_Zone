using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CyberCafe.Contracts;
using CyberCafe.Desktop.Services;
using CyberCafe.Domain;

namespace CyberCafe.Desktop.ViewModels;

/// <summary>
/// Aviso de la esquina inferior derecha cuando un billar o una consola se queda sin tiempo.
/// El sonido se repite hasta que el usuario pulsa «Detener alarma».
/// </summary>
public partial class AlarmViewModel : ObservableObject
{
    private readonly AlarmPlayer _player;
    private readonly List<string> _devices = [];
    private string? _soundSource;

    public AlarmViewModel(AlarmPlayer player)
    {
        _player = player;
    }

    [ObservableProperty]
    private bool _isVisible;

    [ObservableProperty]
    private string _titleText = "Se acabó el tiempo";

    [ObservableProperty]
    private string _devicesText = string.Empty;

    /// <summary>Motivo por el que no se pudo reproducir el audio, si aplica.</summary>
    public string? SoundErrorText => _player.LastError;

    public bool HasSoundError => !string.IsNullOrWhiteSpace(SoundErrorText);

    public void SetSoundSource(string? soundSource) => _soundSource = soundSource;

    public void Notify(SessionExpiredNotice notice)
    {
        // Las PCs ya se bloquean solas con su agente; la alarma es para billares y consolas.
        if (notice.ResourceType == ResourceType.Pc)
        {
            return;
        }

        if (!_devices.Contains(notice.ResourceName))
        {
            _devices.Add(notice.ResourceName);
        }

        DevicesText = string.Join("  ·  ", _devices);
        TitleText = _devices.Count == 1
            ? "Se acabó el tiempo"
            : $"{_devices.Count} equipos sin tiempo";
        IsVisible = true;

        if (!_player.IsPlaying)
        {
            _player.Play(_soundSource);
        }

        OnPropertyChanged(nameof(SoundErrorText));
        OnPropertyChanged(nameof(HasSoundError));
    }

    [RelayCommand]
    private void Stop()
    {
        _devices.Clear();
        IsVisible = false;
        _player.Stop();
    }

    public void Reset() => Stop();
}

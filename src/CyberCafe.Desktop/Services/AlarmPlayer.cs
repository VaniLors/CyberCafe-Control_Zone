using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using CyberCafe.Data;

namespace CyberCafe.Desktop.Services;

/// <summary>
/// Reproduce el sonido de la alarma en bucle hasta que el usuario pulse «Detener».
/// En Windows usa PlaySound para WAV y MCI (winmm) para MP3, sin paquetes adicionales.
/// En Linux usa ffplay, mpv o paplay/aplay si están instalados.
/// </summary>
public sealed class AlarmPlayer : IDisposable
{
    private const string MciAlias = "cybercafe_alarm";

    private readonly object _sync = new();
    private Process? _process;
    private bool _mciOpen;
    private bool _playSoundActive;
    private bool _disposed;

    public bool IsPlaying { get; private set; }

    /// <summary>Último problema al reproducir; la interfaz lo muestra para diagnosticar.</summary>
    public string? LastError { get; private set; }

    public void Play(string? soundSource)
    {
        LastError = null;

        var path = ResolveSoundPath(soundSource);
        if (path is null)
        {
            LastError = "No se pudo crear el timbre por defecto. Revisa la carpeta de datos de CyberCafe.";
            return;
        }

        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            StopCore();

            try
            {
                if (OperatingSystem.IsWindows())
                {
                    StartWindows(path);
                }
                else
                {
                    StartUnix(path);
                }

                IsPlaying = true;
            }
            catch (Exception ex)
            {
                // Un MP3 puede fallar si la PC no trae el codec MPEG. En ese caso
                // se sigue avisando con el timbre WAV incluido, sin dejar de sonar.
                var originalError = ex.Message;
                StopCore();

                var fallback = AlarmTone.EnsureDefaultSound();
                if (!string.IsNullOrWhiteSpace(fallback) &&
                    !string.Equals(
                        Path.GetFullPath(fallback),
                        Path.GetFullPath(path),
                        StringComparison.OrdinalIgnoreCase))
                {
                    try
                    {
                        if (OperatingSystem.IsWindows())
                        {
                            StartWindows(fallback);
                        }
                        else
                        {
                            StartUnix(fallback);
                        }

                        IsPlaying = true;
                        LastError = $"{originalError} Se usa el timbre de respaldo.";
                        return;
                    }
                    catch
                    {
                        StopCore();
                    }
                }

                LastError = originalError;
            }
        }
    }

    public void Stop()
    {
        lock (_sync)
        {
            StopCore();
        }
    }

    public void Dispose()
    {
        lock (_sync)
        {
            _disposed = true;
            StopCore();
        }
    }

    private void StopCore()
    {
        IsPlaying = false;

        if (_playSoundActive)
        {
            try
            {
                PlaySound(null, IntPtr.Zero, 0);
            }
            catch
            {
                // Sin acción: el sonido se corta igualmente al cerrar la aplicación.
            }

            _playSoundActive = false;
        }

        if (_mciOpen)
        {
            try
            {
                MciSendString($"close {MciAlias}", null, 0, IntPtr.Zero);
            }
            catch
            {
                // Sin acción: el alias se libera al cerrar la aplicación.
            }

            _mciOpen = false;
        }

        var process = _process;
        _process = null;
        if (process is null)
        {
            return;
        }

        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch
        {
            // El reproductor ya terminó.
        }

        process.Dispose();
    }

    private void StartWindows(string path)
    {
        var isWave = Path.GetExtension(path).Equals(".wav", StringComparison.OrdinalIgnoreCase);

        // WAV en bucle con PlaySound: no depende de codecs instalados.
        if (isWave)
        {
            if (PlaySound(path, IntPtr.Zero, SndFilename | SndAsync | SndLoop | SndNoDefault))
            {
                _playSoundActive = true;
                return;
            }

            throw new InvalidOperationException(
                "No se pudo reproducir el WAV. Revisa el dispositivo de audio de Windows y que el volumen no esté silenciado.");
        }

        // MP3 con MCI. Algunas ediciones de Windows no traen el codec MPEG.
        MciSendString($"close {MciAlias}", null, 0, IntPtr.Zero);
        var opened = MciSendString(
            $"open \"{path}\" type mpegvideo alias {MciAlias}", null, 0, IntPtr.Zero);

        if (opened != 0)
        {
            opened = MciSendString(
                $"open \"{path}\" alias {MciAlias}", null, 0, IntPtr.Zero);
        }

        if (opened != 0)
        {
            throw new InvalidOperationException(
                "No se pudo abrir el MP3. Esa PC no tiene el codec MPEG de Windows; usa un WAV o instala el Paquete de funciones multimedia.");
        }

        _mciOpen = true;
        if (MciSendString($"play {MciAlias} repeat", null, 0, IntPtr.Zero) != 0)
        {
            MciSendString($"close {MciAlias}", null, 0, IntPtr.Zero);
            _mciOpen = false;
            throw new InvalidOperationException(
                "No se pudo reproducir el MP3. Revisa el dispositivo de audio o usa un WAV.");
        }
    }

    private void StartUnix(string path)
    {
        var (executable, arguments) = FindUnixPlayer(path)
            ?? throw new InvalidOperationException(
                "No hay reproductor de audio. Instala ffplay, mpv, paplay o aplay.");

        var info = new ProcessStartInfo
        {
            FileName = executable,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        _process = Process.Start(info)
            ?? throw new InvalidOperationException("No se pudo iniciar el reproductor.");
    }

    private static (string Executable, string[] Arguments)? FindUnixPlayer(string path)
    {
        var ffplay = FindExecutable("ffplay");
        if (ffplay is not null)
        {
            return (ffplay, ["-nodisp", "-autoexit", "-loglevel", "quiet", "-loop", "0", path]);
        }

        var mpv = FindExecutable("mpv");
        if (mpv is not null)
        {
            return (mpv, ["--no-video", "--really-quiet", "--loop=inf", path]);
        }

        var extension = Path.GetExtension(path);
        if (extension.Equals(".wav", StringComparison.OrdinalIgnoreCase))
        {
            var paplay = FindExecutable("paplay");
            if (paplay is not null)
            {
                return (paplay, [path]);
            }

            var aplay = FindExecutable("aplay");
            if (aplay is not null)
            {
                return (aplay, ["-q", path]);
            }
        }

        return null;
    }

    private static string? FindExecutable(string name)
    {
        string[] candidates =
        [
            "/usr/bin", "/usr/local/bin", "/bin", "/opt/homebrew/bin", "/snap/bin",
        ];

        foreach (var directory in candidates)
        {
            var path = Path.Combine(directory, name);
            if (File.Exists(path))
            {
                return path;
            }
        }

        return null;
    }

    private string? ResolveSoundPath(string? soundSource)
    {
        if (!string.IsNullOrWhiteSpace(soundSource))
        {
            var value = soundSource.Trim();
            var path = Path.IsPathRooted(value)
                ? value
                : Path.Combine(
                    AppPaths.DataDirectory,
                    value.Replace('/', Path.DirectorySeparatorChar));

            if (File.Exists(path))
            {
                return path;
            }

            LastError = "No se encontró el audio guardado. Vuelve a elegirlo en Ajustes → Alarma; mientras tanto suena el timbre por defecto.";
        }

        return AlarmTone.EnsureDefaultSound();
    }

    [DllImport("winmm.dll", EntryPoint = "PlaySoundW", ExactSpelling = true, CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool PlaySound(string? pszSound, IntPtr hmod, uint fdwSound);

    private const uint SndAsync = 0x0001;
    private const uint SndNoDefault = 0x0002;
    private const uint SndLoop = 0x0008;
    private const uint SndFilename = 0x00020000;

    // winmm exporta "mciSendStringW" con eme minúscula. Si se deja que .NET añada la W
    // al nombre C# "MciSendString", busca "MciSendStringW" y no encuentra el entry point.
    [DllImport("winmm.dll", EntryPoint = "mciSendStringW", ExactSpelling = true, CharSet = CharSet.Unicode, SetLastError = false)]
    private static extern int MciSendString(
        string command,
        StringBuilder? returnString,
        int returnLength,
        IntPtr hwndCallback);
}

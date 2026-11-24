using CyberCafe.Data;

namespace CyberCafe.Desktop.Services;

/// <summary>
/// Genera un timbre de alarma propio para no depender de archivos externos.
/// Se escribe una sola vez en la carpeta de datos.
/// </summary>
internal static class AlarmTone
{
    private const int SampleRate = 22050;
    private const string FileName = "alarma-default.wav";

    public static string? EnsureDefaultSound()
    {
        try
        {
            var directory = Path.Combine(AppPaths.DataDirectory, "sounds");
            Directory.CreateDirectory(directory);
            var path = Path.Combine(directory, FileName);
            if (File.Exists(path))
            {
                return path;
            }

            var samples = new List<short>(SampleRate * 3);
            double[] frequencies = [880, 660, 880, 660, 880, 660];
            foreach (var frequency in frequencies)
            {
                AppendTone(samples, frequency, 0.22);
                AppendSilence(samples, 0.06);
            }

            AppendSilence(samples, 0.45);
            WriteWave(path, samples);
            return path;
        }
        catch
        {
            return null;
        }
    }

    private static void AppendTone(List<short> samples, double frequency, double seconds)
    {
        var count = (int)(SampleRate * seconds);
        var fade = Math.Max(1, (int)(SampleRate * 0.012));
        for (var i = 0; i < count; i++)
        {
            var envelope = 1.0;
            if (i < fade)
            {
                envelope = (double)i / fade;
            }
            else if (i > count - fade)
            {
                envelope = (double)(count - i) / fade;
            }

            var value = Math.Sin(2 * Math.PI * frequency * i / SampleRate) * 0.38 * envelope;
            samples.Add((short)(value * short.MaxValue));
        }
    }

    private static void AppendSilence(List<short> samples, double seconds)
    {
        var count = (int)(SampleRate * seconds);
        for (var i = 0; i < count; i++)
        {
            samples.Add(0);
        }
    }

    private static void WriteWave(string path, List<short> samples)
    {
        using var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
        using var writer = new BinaryWriter(stream);

        var dataBytes = samples.Count * sizeof(short);
        writer.Write("RIFF"u8.ToArray());
        writer.Write(36 + dataBytes);
        writer.Write("WAVE"u8.ToArray());
        writer.Write("fmt "u8.ToArray());
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(SampleRate);
        writer.Write(SampleRate * sizeof(short));
        writer.Write((short)sizeof(short));
        writer.Write((short)16);
        writer.Write("data"u8.ToArray());
        writer.Write(dataBytes);

        foreach (var sample in samples)
        {
            writer.Write(sample);
        }
    }
}

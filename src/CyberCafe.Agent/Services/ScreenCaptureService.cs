using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using SkiaSharp;

namespace CyberCafe.Agent.Services;

public sealed record ScreenCapture(byte[] Png, string? ForegroundProcess, string? WindowTitle);

/// <summary>
/// Captura el escritorio de Windows con GDI y lo codifica a PNG con SkiaSharp.
/// No guarda archivos: la imagen viaja directo a la central por HTTP.
/// Solo se usa mientras el encargado tiene abierto el monitoreo.
/// </summary>
public sealed class ScreenCaptureService
{
    private const uint SrcCopy = 0x00CC0020;
    private const uint CaptureBlt = 0x40000000;
    private const uint DibRgbColors = 0;

    private const int SmXVirtualScreen = 76;
    private const int SmYVirtualScreen = 77;
    private const int SmCxVirtualScreen = 78;
    private const int SmCyVirtualScreen = 79;

    public ScreenCapture? Capture()
    {
        if (!OperatingSystem.IsWindows())
        {
            return null;
        }

        var foreground = ReadForeground();
        var screenDc = IntPtr.Zero;
        var memoryDc = IntPtr.Zero;
        var bitmap = IntPtr.Zero;
        var previousBitmap = IntPtr.Zero;

        try
        {
            var left = GetSystemMetrics(SmXVirtualScreen);
            var top = GetSystemMetrics(SmYVirtualScreen);
            var width = GetSystemMetrics(SmCxVirtualScreen);
            var height = GetSystemMetrics(SmCyVirtualScreen);
            if (width <= 0 || height <= 0)
            {
                return null;
            }

            screenDc = GetDC(IntPtr.Zero);
            if (screenDc == IntPtr.Zero)
            {
                return null;
            }

            memoryDc = CreateCompatibleDC(screenDc);
            bitmap = CreateCompatibleBitmap(screenDc, width, height);
            if (memoryDc == IntPtr.Zero || bitmap == IntPtr.Zero)
            {
                return null;
            }

            previousBitmap = SelectObject(memoryDc, bitmap);
            if (!BitBlt(memoryDc, 0, 0, width, height, screenDc, left, top, SrcCopy | CaptureBlt))
            {
                return null;
            }

            var stride = width * 4;
            var raw = new byte[stride * height];
            var info = new BITMAPINFO
            {
                Header = new BITMAPINFOHEADER
                {
                    Size = (uint)Marshal.SizeOf<BITMAPINFOHEADER>(),
                    Width = width,
                    Height = height,
                    Planes = 1,
                    BitCount = 32,
                    Compression = 0,
                    SizeImage = (uint)raw.Length,
                },
            };

            var pinnedRaw = GCHandle.Alloc(raw, GCHandleType.Pinned);
            try
            {
                var read = GetDIBits(
                    memoryDc,
                    bitmap,
                    0,
                    (uint)height,
                    pinnedRaw.AddrOfPinnedObject(),
                    ref info,
                    DibRgbColors);
                if (read == 0)
                {
                    return null;
                }
            }
            finally
            {
                pinnedRaw.Free();
            }

            // GetDIBits devuelve las filas de abajo hacia arriba; Skia las espera al revés.
            var flipped = new byte[raw.Length];
            for (var row = 0; row < height; row++)
            {
                Buffer.BlockCopy(raw, (height - 1 - row) * stride, flipped, row * stride, stride);
            }

            var pinnedPixels = GCHandle.Alloc(flipped, GCHandleType.Pinned);
            try
            {
                using var surface = new SKBitmap(new SKImageInfo(
                    width,
                    height,
                    SKColorType.Bgra8888,
                    SKAlphaType.Premul));
                surface.SetPixels(pinnedPixels.AddrOfPinnedObject());

                using var image = SKImage.FromBitmap(surface);
                using var data = image.Encode(SKEncodedImageFormat.Png, 75);
                var png = data?.ToArray();
                return png is { Length: > 0 }
                    ? new ScreenCapture(png, foreground.Process, foreground.Title)
                    : null;
            }
            finally
            {
                pinnedPixels.Free();
            }
        }
        catch
        {
            // Un cambio de resolución o una sesión bloqueada no debe tumbar el agente.
            return null;
        }
        finally
        {
            if (previousBitmap != IntPtr.Zero && memoryDc != IntPtr.Zero)
            {
                SelectObject(memoryDc, previousBitmap);
            }

            if (bitmap != IntPtr.Zero)
            {
                DeleteObject(bitmap);
            }

            if (memoryDc != IntPtr.Zero)
            {
                DeleteDC(memoryDc);
            }

            if (screenDc != IntPtr.Zero)
            {
                ReleaseDC(IntPtr.Zero, screenDc);
            }
        }
    }

    private static (string? Process, string? Title) ReadForeground()
    {
        try
        {
            var window = GetForegroundWindow();
            if (window == IntPtr.Zero)
            {
                return (null, null);
            }

            _ = GetWindowThreadProcessId(window, out var processId);
            using var process = Process.GetProcessById((int)processId);
            var title = new StringBuilder(512);
            _ = GetWindowText(window, title, title.Capacity);
            return (process.ProcessName, title.ToString());
        }
        catch
        {
            return (null, null);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFOHEADER
    {
        public uint Size;
        public int Width;
        public int Height;
        public ushort Planes;
        public ushort BitCount;
        public uint Compression;
        public uint SizeImage;
        public int XPelsPerMeter;
        public int YPelsPerMeter;
        public uint ColorsUsed;
        public uint ColorsImportant;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFO
    {
        public BITMAPINFOHEADER Header;
    }

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);

    [DllImport("user32.dll")]
    private static extern IntPtr GetDC(IntPtr window);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(IntPtr window, IntPtr dc);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleDC(IntPtr dc);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int width, int height);

    [DllImport("gdi32.dll")]
    private static extern IntPtr SelectObject(IntPtr dc, IntPtr bitmap);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr bitmap);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(IntPtr dc);

    [DllImport("gdi32.dll")]
    private static extern bool BitBlt(
        IntPtr destination,
        int x,
        int y,
        int width,
        int height,
        IntPtr source,
        int sourceX,
        int sourceY,
        uint operation);

    [DllImport("gdi32.dll")]
    private static extern int GetDIBits(
        IntPtr dc,
        IntPtr bitmap,
        uint start,
        uint count,
        IntPtr bits,
        ref BITMAPINFO info,
        uint usage);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr window, StringBuilder text, int count);
}

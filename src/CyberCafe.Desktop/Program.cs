using Avalonia;
using CyberCafe.Desktop.Services;

namespace CyberCafe.Desktop;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        var singleInstance = new DesktopSingleInstance();
        if (!singleInstance.TryBecomePrimary())
        {
            singleInstance.SignalPrimary();
            singleInstance.Dispose();
            return 0;
        }

        App.SingleInstance = singleInstance;
        try
        {
            return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
        finally
        {
            singleInstance.Dispose();
            App.SingleInstance = null;
        }
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}

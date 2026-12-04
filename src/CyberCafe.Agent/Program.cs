using Avalonia;
using CyberCafe.Agent.Services;

namespace CyberCafe.Agent;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        var singleInstance = new AgentSingleInstance();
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

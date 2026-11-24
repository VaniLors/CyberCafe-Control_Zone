using Avalonia.Controls;
using Avalonia.Interactivity;
using CyberCafe.Agent.Services;

namespace CyberCafe.Agent.Views;

/// <summary>
/// Miniventana que se abre desde el icono de bandeja del agente.
/// No cierra el agente: solo se oculta.
/// </summary>
public partial class SessionMiniWindow : Window
{
    public SessionMiniWindow()
        : this(new AgentRuntime(
            new AgentConfigStore(),
            new AgentConfig("127.0.0.1", 5080, "PC-01", "DEMO", Environment.MachineName)))
    {
    }

    public SessionMiniWindow(AgentRuntime runtime)
    {
        InitializeComponent();
        DataContext = runtime;

        Closing += (_, e) =>
        {
            e.Cancel = true;
            Hide();
        };
    }

    private void OnClose(object? sender, RoutedEventArgs e) => Hide();
}

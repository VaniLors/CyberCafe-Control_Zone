using Avalonia.Controls;
using Avalonia.Interactivity;
using CyberCafe.Agent.Services;
using CyberCafe.Contracts;

namespace CyberCafe.Agent.Views;

public partial class SetupWindow : Window
{
    private readonly AgentConfigStore _store;

    public SetupWindow()
        : this(new AgentConfigStore(), null)
    {
    }

    public SetupWindow(AgentConfigStore store, AgentConfig? existing)
    {
        _store = store;
        InitializeComponent();

        var machine = !string.IsNullOrWhiteSpace(existing?.MachineName)
            ? existing!.MachineName
            : Environment.MachineName;

        this.FindControl<TextBox>("ServerBox")!.Text = existing?.ServerHost ?? string.Empty;
        this.FindControl<TextBox>("PortBox")!.Text =
            (existing?.ServerPort ?? AgentDefaults.DefaultPort).ToString();
        this.FindControl<TextBox>("CodeBox")!.Text = existing?.ResourceCode ?? string.Empty;
        this.FindControl<TextBox>("KeyBox")!.Text = existing?.AgentKey ?? string.Empty;
        this.FindControl<TextBox>("MachineBox")!.Text = machine;

        this.FindControl<TextBlock>("PathText")!.Text =
            $"Archivo de configuración: {store.ConfigPath}";

        if (existing is not null)
        {
            this.FindControl<TextBlock>("SubtitleText")!.Text =
                $"Configuración actual del equipo {existing.ResourceCode}.";
        }

        Opened += (_, _) => this.FindControl<TextBox>("ServerBox")!.Focus();
    }

    public event Action<AgentConfig>? Saved;

    private void OnSave(object? sender, RoutedEventArgs e)
    {
        var host = this.FindControl<TextBox>("ServerBox")!.Text?.Trim() ?? string.Empty;
        var portText = this.FindControl<TextBox>("PortBox")!.Text?.Trim() ?? string.Empty;
        var code = this.FindControl<TextBox>("CodeBox")!.Text?.Trim().ToUpperInvariant() ?? string.Empty;
        var key = this.FindControl<TextBox>("KeyBox")!.Text?.Trim() ?? string.Empty;
        var machine = this.FindControl<TextBox>("MachineBox")!.Text?.Trim();

        if (string.IsNullOrWhiteSpace(host))
        {
            ShowError("Escribe la IP o el nombre de la computadora de la central.");
            return;
        }

        if (!int.TryParse(portText, out var port) || port is < 1 or > 65535)
        {
            ShowError("El puerto debe ser un número entre 1 y 65535. Normalmente es 5080.");
            return;
        }

        if (string.IsNullOrWhiteSpace(code))
        {
            ShowError("Escribe el código de este equipo, por ejemplo PC-01.");
            return;
        }

        if (string.IsNullOrWhiteSpace(key))
        {
            ShowError("Pega la clave de agentes que aparece en Ajustes → Red.");
            return;
        }

        var config = new AgentConfig(
            host,
            port,
            code,
            key,
            string.IsNullOrWhiteSpace(machine) ? Environment.MachineName : machine!);

        try
        {
            _store.SaveConfig(config);
        }
        catch (Exception ex)
        {
            ShowError($"No se pudo guardar la configuración: {ex.Message}");
            return;
        }

        Saved?.Invoke(config);
        Close(true);
    }

    private void OnCancel(object? sender, RoutedEventArgs e) => Close(false);

    private void ShowError(string message)
    {
        var label = this.FindControl<TextBlock>("ErrorText")!;
        label.Text = message;
        label.IsVisible = true;
    }
}

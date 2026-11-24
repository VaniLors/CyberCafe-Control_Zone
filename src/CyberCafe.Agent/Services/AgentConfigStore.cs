using System.Text.Json;
using CyberCafe.Contracts;

namespace CyberCafe.Agent.Services;

public sealed record AgentConfig(
    string ServerHost,
    int ServerPort,
    string ResourceCode,
    string AgentKey,
    string MachineName)
{
    public string BaseUrl => $"http://{ServerHost}:{ServerPort}";
}

public sealed class AgentPersistedState
{
    public string ResourceCode { get; set; } = string.Empty;
    public AgentRuntimeState State { get; set; } = AgentRuntimeState.Locked;
    public int? SessionId { get; set; }
    public DateTimeOffset? SessionStartedAt { get; set; }
    public DateTimeOffset? SessionEndsAt { get; set; }
    public int? PlannedMinutes { get; set; }
    public decimal PrepaidAmount { get; set; }
    public decimal PricePerHour { get; set; }
    public int MinimumMinutes { get; set; }
    public int BillingIncrementMinutes { get; set; }
    public int GraceMinutes { get; set; }
    public string Message { get; set; } = string.Empty;
    public string ResourceName { get; set; } = string.Empty;
}

/// <summary>
/// Guarda la configuración y el último estado conocido del equipo.
/// Si la central se cae, el agente puede seguir descontando el tiempo prepago
/// y bloquear el equipo aunque no haya red.
/// </summary>
public sealed class AgentConfigStore
{
    private readonly object _sync = new();

    public AgentConfigStore()
    {
        var root = Environment.GetEnvironmentVariable("CYBERCAFE_AGENT_DATA_DIR");

        if (string.IsNullOrWhiteSpace(root))
        {
            root = OperatingSystem.IsWindows()
                ? Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                    "CyberCafe")
                : Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "CyberCafe");
        }

        DataDirectory = root;
        ConfigPath = Path.Combine(DataDirectory, "agent.json");
        StatePath = Path.Combine(DataDirectory, "agent.state.json");
    }

    public string DataDirectory { get; }
    public string ConfigPath { get; }
    public string StatePath { get; }

    public AgentConfig? LoadConfig()
    {
        try
        {
            lock (_sync)
            {
                if (!File.Exists(ConfigPath))
                {
                    return null;
                }

                var config = JsonSerializer.Deserialize<AgentConfig>(File.ReadAllText(ConfigPath));
                return config is null || string.IsNullOrWhiteSpace(config.ServerHost) ||
                       string.IsNullOrWhiteSpace(config.ResourceCode)
                    ? null
                    : config;
            }
        }
        catch
        {
            return null;
        }
    }

    public void SaveConfig(AgentConfig config)
    {
        lock (_sync)
        {
            Directory.CreateDirectory(DataDirectory);
            File.WriteAllText(ConfigPath, JsonSerializer.Serialize(config, Options));
        }
    }

    public AgentPersistedState? LoadState()
    {
        try
        {
            lock (_sync)
            {
                return File.Exists(StatePath)
                    ? JsonSerializer.Deserialize<AgentPersistedState>(File.ReadAllText(StatePath))
                    : null;
            }
        }
        catch
        {
            return null;
        }
    }

    public void SaveState(AgentPersistedState state)
    {
        try
        {
            lock (_sync)
            {
                Directory.CreateDirectory(DataDirectory);
                File.WriteAllText(StatePath, JsonSerializer.Serialize(state, Options));
            }
        }
        catch
        {
            // El estado local es una ayuda, no debe tumbar el agente.
        }
    }

    public void ClearState()
    {
        try
        {
            lock (_sync)
            {
                if (File.Exists(StatePath))
                {
                    File.Delete(StatePath);
                }
            }
        }
        catch
        {
            // Igual que arriba: no es crítico.
        }
    }

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
    };
}

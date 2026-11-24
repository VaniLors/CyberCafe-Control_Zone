using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace CyberCafe.Server;

/// <summary>
/// Revisa cada 10 segundos si algún prepago se quedó sin tiempo.
/// El agente también se bloquea solo, pero la central lo respalda.
/// </summary>
public sealed class SessionExpiryWorker : BackgroundService
{
    private readonly CentralService _central;
    private readonly ILogger<SessionExpiryWorker> _logger;

    public SessionExpiryWorker(CentralService central, ILogger<SessionExpiryWorker> logger)
    {
        _central = central;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await _central.AutoExpireAsync(stoppingToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Error en la primera revisión de tiempos");
        }

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(10));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await _central.AutoExpireAsync(stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error revisando tiempos de sesiones");
            }
        }
    }
}

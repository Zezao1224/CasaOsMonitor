using Microsoft.Extensions.Options;

namespace CasaOSMon.Monitoring;

/// <summary>
/// Lê o NAS em um laço separado do resto. Se o NAS cair, a leitura da montagem de rede pode
/// travar por muito tempo; aqui ela roda em outra thread com timeout, e o painel
/// mostra "sem resposta" em vez de congelar. Só existe uma leitura pendente por vez.
/// </summary>
public sealed class NasMonitor(
    INasReader reader,
    MetricsStore store,
    IOptions<MonitorOptions> options,
    ILogger<NasMonitor> logger) : BackgroundService
{
    private Task<NasSnapshot>? _pending;
    private DateTimeOffset _pendingSince;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var opt = options.Value;
        if (!reader.Enabled)
        {
            logger.LogInformation("NAS desligado (Monitor:Nas:Path vazio).");
            return;
        }

        var interval = TimeSpan.FromSeconds(Math.Max(1, opt.IntervalSeconds));
        var timeout = TimeSpan.FromSeconds(Math.Max(2, opt.Nas.TimeoutSeconds));
        logger.LogInformation("Monitorando NAS em {Path} com {Reader}", opt.Nas.Path, reader.GetType().Name);

        using var timer = new PeriodicTimer(interval);
        do
        {
            store.AddNas(await ReadWithTimeout(opt.Nas, timeout, stoppingToken));
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task<NasSnapshot> ReadWithTimeout(NasOptions nas, TimeSpan timeout, CancellationToken ct)
    {
        if (_pending is null)
        {
            _pending = Task.Run(reader.Read, CancellationToken.None);
            _pendingSince = DateTimeOffset.Now;
        }

        var finished = await Task.WhenAny(_pending, Task.Delay(timeout, ct)) == _pending;
        if (!finished)
        {
            var waiting = DateTimeOffset.Now - _pendingSince;
            logger.LogWarning("NAS sem resposta há {Seconds:0}s", waiting.TotalSeconds);
            return NasSnapshot.Failed(nas, NasState.Unresponsive,
                $"O NAS não responde há {Format.Duration(waiting)}.");
        }

        var task = _pending;
        _pending = null;
        try
        {
            return await task;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Falha ao ler o NAS");
            return NasSnapshot.Failed(nas, NasState.Error, ex.Message);
        }
    }
}

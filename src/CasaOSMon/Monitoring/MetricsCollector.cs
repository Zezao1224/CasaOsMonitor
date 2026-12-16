using Microsoft.Extensions.Options;

namespace CasaOSMon.Monitoring;

public sealed class MetricsCollector(
    IMetricsReader reader,
    MetricsStore store,
    IOptions<MonitorOptions> options,
    ILogger<MetricsCollector> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromSeconds(Math.Max(1, options.Value.IntervalSeconds));
        logger.LogInformation("Coletando métricas com {Reader} a cada {Interval}s",
            reader.GetType().Name, interval.TotalSeconds);

        using var timer = new PeriodicTimer(interval);
        do
        {
            try
            {
                store.Add(reader.Read());
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Falha ao ler as métricas");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}

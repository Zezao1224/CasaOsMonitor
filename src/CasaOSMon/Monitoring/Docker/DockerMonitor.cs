using Microsoft.Extensions.Options;

namespace CasaOSMon.Monitoring.Docker;

public sealed class DockerMonitor(
    IDockerReader reader,
    MetricsStore store,
    IOptions<MonitorOptions> options,
    ILogger<DockerMonitor> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!reader.Enabled)
        {
            logger.LogInformation("Containers desligado (Monitor:Docker:Url vazio).");
            return;
        }

        var opt = options.Value;
        logger.LogInformation("Monitorando containers em {Url} com {Reader}", opt.Docker.Url, reader.GetType().Name);

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Math.Max(1, opt.IntervalSeconds)));
        do
        {
            try
            {
                store.SetContainers(await reader.ReadAsync(stoppingToken));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Falha ao ler os containers");
                store.SetContainers(new ContainersSnapshot(DateTimeOffset.Now, [], ex.Message));
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}

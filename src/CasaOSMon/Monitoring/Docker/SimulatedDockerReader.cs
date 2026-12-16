namespace CasaOSMon.Monitoring.Docker;

/// <summary>Containers de mentira para desenvolver a tela fora do servidor.</summary>
public sealed class SimulatedDockerReader : IDockerReader
{
    private const long MB = 1024L * 1024;
    private readonly DateTimeOffset _now = DateTimeOffset.Now;

    public bool Enabled => true;

    public Task<ContainersSnapshot> ReadAsync(CancellationToken ct)
    {
        ContainerInfo Running(string name, string image, double cpu, long memMb, TimeSpan up,
            ContainerHealth health = ContainerHealth.None, int restarts = 0) =>
            new(name, name, image, name, "running", "Up", health, null, false, _now - up, null, restarts,
                Jitter(cpu), (long)(memMb * MB * (0.95 + Random.Shared.NextDouble() * 0.1)));

        ContainerInfo Exited(string name, string image, int code, TimeSpan ago) =>
            new(name, name, image, name, "exited", $"Exited ({code})", ContainerHealth.None, code, false,
                _now - ago - TimeSpan.FromDays(1), _now - ago, 0, null, null);

        ContainerInfo[] all =
        [
            Running("media-server", "lscr.io/linuxserver/jellyfin:latest", 12, 820, TimeSpan.FromDays(12), ContainerHealth.Healthy),
            Running("nextcloud", "nextcloud:29-apache", 3, 410, TimeSpan.FromDays(12)),
            Running("pihole", "pihole/pihole:latest", 0.4, 95, TimeSpan.FromDays(30), ContainerHealth.Unhealthy),
            Running("home-assistant", "ghcr.io/home-assistant/home-assistant:stable", 2.1, 380, TimeSpan.FromHours(5), restarts: 3),
            Running("casaos-monitor", "casaos-monitor:latest", 0.8, 70, TimeSpan.FromMinutes(42), ContainerHealth.Healthy),
            Running("casaos-monitor-docker-proxy", "tecnativa/docker-socket-proxy:latest", 0.1, 12, TimeSpan.FromMinutes(42)),
            Exited("backup-job", "restic/restic:latest", 0, TimeSpan.FromHours(3)),
            Exited("transmission", "lscr.io/linuxserver/transmission:latest", 1, TimeSpan.FromMinutes(25)),
        ];

        var ordered = all.OrderBy(c => c.Group).ThenBy(c => c.Name).ToArray();
        return Task.FromResult(new ContainersSnapshot(DateTimeOffset.Now, ordered, Simulated: true));
    }

    private static double Jitter(double v) => Math.Max(0, v * (0.7 + Random.Shared.NextDouble() * 0.6));
}

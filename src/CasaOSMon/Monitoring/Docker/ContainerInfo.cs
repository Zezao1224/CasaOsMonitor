namespace CasaOSMon.Monitoring.Docker;

public enum ContainerHealth { None, Starting, Healthy, Unhealthy }

/// <summary>Ordem na tela: problemas primeiro.</summary>
public enum ContainerGroup { Problem = 0, Running = 1, Stopped = 2 }

public sealed record ContainerInfo(
    string Id,
    string Name,
    string Image,
    string? Project,
    string State,             // running, exited, restarting, paused, created, dead
    string DockerStatus,      // texto do Docker, ex.: "Up 3 days (healthy)"
    ContainerHealth Health,
    int? ExitCode,
    bool OomKilled,
    DateTimeOffset? StartedAt,
    DateTimeOffset? FinishedAt,
    int RestartCount,
    double? CpuPercent,       // % do servidor inteiro (0–100), não por núcleo
    long? MemoryBytes)
{
    public bool IsRunning => State == "running";

    // 143 = SIGTERM e 137 = SIGKILL: é o que um "docker stop" normal deixa. Só é problema se foi falta de memória.
    private bool StoppedWithError =>
        State == "exited" && (OomKilled || ExitCode is not (null or 0 or 137 or 143));

    public ContainerGroup Group =>
        State is "restarting" or "dead" || Health == ContainerHealth.Unhealthy || StoppedWithError
            ? ContainerGroup.Problem
            : State is "running" or "paused" ? ContainerGroup.Running
            : ContainerGroup.Stopped;
}

public sealed record ContainersSnapshot(
    DateTimeOffset Timestamp,
    IReadOnlyList<ContainerInfo> Containers,
    string? Error = null,
    bool Simulated = false)
{
    // Os três grupos não se sobrepõem: um container rodando mas "não saudável" conta só em Problems.
    public int Running => Containers.Count(c => c.Group == ContainerGroup.Running);
    public int Stopped => Containers.Count(c => c.Group == ContainerGroup.Stopped);
    public int Problems => Containers.Count(c => c.Group == ContainerGroup.Problem);
}

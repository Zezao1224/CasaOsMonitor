namespace CasaOSMon.Monitoring;

public enum NasState
{
    NotConfigured,
    Online,
    Unresponsive,
    Error,
}

public sealed record NasSnapshot(
    DateTimeOffset Timestamp,
    string Label,
    string Path,
    NasState State,
    string? FsType = null,
    string? Source = null,
    long TotalBytes = 0,
    long UsedBytes = 0,
    long FreeBytes = 0,
    double? ReadBytesPerSec = null,
    double? WriteBytesPerSec = null,
    double? LatencyMs = null,
    string? Message = null,
    bool Simulated = false)
{
    /// <summary>Igual ao df: usado / (usado + disponível).</summary>
    public double Percent => SystemSnapshot.Percent(UsedBytes, UsedBytes + FreeBytes);

    /// <summary>Leitura + escrita; null quando o tipo de montagem não informa tráfego.</summary>
    public double? ThroughputBytesPerSec =>
        ReadBytesPerSec is null && WriteBytesPerSec is null ? null
        : (ReadBytesPerSec ?? 0) + (WriteBytesPerSec ?? 0);

    public static NasSnapshot Failed(NasOptions opt, NasState state, string message) =>
        new(DateTimeOffset.Now, opt.Label, opt.Path, state, Message: message);
}

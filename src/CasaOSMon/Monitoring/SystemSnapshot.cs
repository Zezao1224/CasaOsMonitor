namespace CasaOSMon.Monitoring;

public sealed record SystemSnapshot(
    DateTimeOffset Timestamp,
    double CpuPercent,
    int CpuCores,
    CpuInfo Cpu,
    IReadOnlyList<CoreUsage> Cores,
    double Load1,
    double Load5,
    double Load15,
    long MemTotalBytes,
    long MemAvailableBytes,
    long SwapTotalBytes,
    long SwapFreeBytes,
    TimeSpan Uptime,
    IReadOnlyList<DiskUsage> Disks,
    bool Simulated)
{
    public long MemUsedBytes => MemTotalBytes - MemAvailableBytes;
    public double MemPercent => Percent(MemUsedBytes, MemTotalBytes);

    public long SwapUsedBytes => SwapTotalBytes - SwapFreeBytes;
    public double SwapPercent => Percent(SwapUsedBytes, SwapTotalBytes);

    internal static double Percent(long part, long total) =>
        total <= 0 ? 0 : Math.Clamp(part * 100.0 / total, 0, 100);
}

/// <summary>
/// Mesmos números do <c>df</c>: Used = total − livre real; Free = disponível para usuários comuns
/// (sem a reserva do root, ~5% no ext4); Percent = Used / (Used + Free).
/// </summary>
public sealed record DiskUsage(string Label, string Path, long TotalBytes, long UsedBytes, long FreeBytes, string? Error = null)
{
    public bool Available => Error is null;
    public double Percent => SystemSnapshot.Percent(UsedBytes, UsedBytes + FreeBytes);

    public static DiskUsage FromDrive(string label, string path, DriveInfo drive) =>
        new(label, path, drive.TotalSize, drive.TotalSize - drive.TotalFreeSpace, drive.AvailableFreeSpace);
}

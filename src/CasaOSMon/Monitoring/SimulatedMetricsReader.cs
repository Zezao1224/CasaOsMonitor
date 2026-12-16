namespace CasaOSMon.Monitoring;

/// <summary>
/// Gera valores de mentira para desenvolver a interface fora do Linux.
/// </summary>
public sealed class SimulatedMetricsReader : IMetricsReader
{
    private const long GB = 1024L * 1024 * 1024;

    private readonly DateTimeOffset _bootTime = DateTimeOffset.Now.AddDays(-3).AddHours(-7);
    private readonly CpuInfo _info = new(CpuVendor.Amd, "AMD Ryzen 5 5600G with Radeon Graphics", 6, 12);
    private readonly double[] _cores = new double[12];
    private double _cpu = 20;
    private double _memUsed = 6.5 * GB;

    public SystemSnapshot Read()
    {
        _cpu = Drift(_cpu, 8, 2, 98);
        _memUsed = Drift(_memUsed, 0.15 * GB, 3 * GB, 14 * GB);

        const long memTotal = 16 * GB;
        var load = _cpu / 100 * 4;

        // Cada núcleo oscila em volta do total; o núcleo 0 trabalha mais (como costuma ser).
        for (var i = 0; i < _cores.Length; i++)
            _cores[i] = Math.Clamp(_cpu * (i == 0 ? 1.6 : 0.8) + (Random.Shared.NextDouble() * 2 - 1) * 15, 0, 100);

        return new SystemSnapshot(
            Timestamp: DateTimeOffset.Now,
            CpuPercent: _cpu,
            CpuCores: _cores.Length,
            Cpu: _info,
            Cores: _cores.Select((p, i) => new CoreUsage(i, p, 3200 + Random.Shared.Next(-900, 1200))).ToArray(),
            Load1: load, Load5: load * 0.9, Load15: load * 0.8,
            MemTotalBytes: memTotal,
            MemAvailableBytes: memTotal - (long)_memUsed,
            SwapTotalBytes: 2 * GB,
            SwapFreeBytes: (long)(1.7 * GB),
            Uptime: DateTimeOffset.Now - _bootTime,
            Disks:
            [
                new DiskUsage("Sistema", "/", 64 * GB, 20 * GB, 41 * GB),
                new DiskUsage("DATA", "/host/data", 2000 * GB, 1670 * GB, 230 * GB),
            ],
            Simulated: true);
    }

    private static double Drift(double value, double step, double min, double max) =>
        Math.Clamp(value + (Random.Shared.NextDouble() * 2 - 1) * step, min, max);
}

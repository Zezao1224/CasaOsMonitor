using System.Globalization;
using Microsoft.Extensions.Options;

namespace CasaOSMon.Monitoring;

/// <summary>
/// Lê métricas direto dos arquivos de texto do kernel Linux (/proc).
/// Não é thread-safe: só o MetricsCollector deve chamar Read().
/// </summary>
public sealed class LinuxMetricsReader(IOptions<MonitorOptions> options) : IMetricsReader
{
    private readonly MonitorOptions _opt = options.Value;
    private CpuTimes? _previousCpu;
    private Dictionary<int, CpuTimes> _previousCores = [];

    public SystemSnapshot Read()
    {
        var (cpu, coreTimes) = ReadCpu();
        var cpuPercent = CpuPercent(_previousCpu, cpu);
        _previousCpu = cpu;

        var (info, mhz) = ReadCpuInfo(coreTimes.Count);
        var cores = coreTimes
            .OrderBy(c => c.Key)
            .Select((c, i) => new CoreUsage(
                c.Key,
                CpuPercent(_previousCores.GetValueOrDefault(c.Key), c.Value),
                i < mhz.Length ? mhz[i] : null))
            .ToArray();
        _previousCores = coreTimes;

        var mem = ReadMemInfo();
        var (l1, l5, l15) = ReadLoadAvg();

        return new SystemSnapshot(
            Timestamp: DateTimeOffset.Now,
            CpuPercent: cpuPercent,
            CpuCores: cores.Length,
            Cpu: info,
            Cores: cores,
            Load1: l1, Load5: l5, Load15: l15,
            MemTotalBytes: mem.GetValueOrDefault("MemTotal"),
            MemAvailableBytes: mem.GetValueOrDefault("MemAvailable"),
            SwapTotalBytes: mem.GetValueOrDefault("SwapTotal"),
            SwapFreeBytes: mem.GetValueOrDefault("SwapFree"),
            Uptime: ReadUptime(),
            Disks: DiskReader.Read(_opt.Disks),
            Simulated: false);
    }

    private string ProcFile(string name) => Path.Combine(_opt.ProcPath, name);

    // /proc/stat: "cpu  user nice system idle iowait irq softirq steal guest guest_nice"
    //             "cpu0 ..." "cpu1 ..." (um por processador lógico; números podem pular se algum estiver offline)
    private (CpuTimes Total, Dictionary<int, CpuTimes> Cores) ReadCpu()
    {
        CpuTimes? total = null;
        var cores = new Dictionary<int, CpuTimes>();

        foreach (var line in File.ReadLines(ProcFile("stat")))
        {
            if (!line.StartsWith("cpu", StringComparison.Ordinal)) break;

            var fields = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var times = ParseTimes(fields);
            if (fields[0] == "cpu") total = times;
            else if (int.TryParse(fields[0].AsSpan(3), CultureInfo.InvariantCulture, out var index)) cores[index] = times;
        }

        return (total ?? throw new InvalidDataException("Linha 'cpu' não encontrada em /proc/stat."), cores);
    }

    private static CpuTimes ParseTimes(string[] fields)
    {
        var v = fields.Skip(1).Take(8).Select(s => ulong.Parse(s, CultureInfo.InvariantCulture)).ToArray();
        ulong sum = 0;
        foreach (var x in v) sum += x;
        return new CpuTimes(v[3] + v[4], sum); // idle + iowait
    }

    private (CpuInfo, double?[]) ReadCpuInfo(int threads)
    {
        var file = ProcFile("cpuinfo");
        if (!File.Exists(file)) return (CpuInfo.Unknown with { Threads = threads }, []);

        var (info, mhz) = CpuInfoReader.Read(file);
        return (info with { Threads = threads }, mhz);
    }

    private static double CpuPercent(CpuTimes? previous, CpuTimes current)
    {
        // Na primeira leitura usa a média desde o boot.
        var idle = current.Idle - (previous?.Idle ?? 0);
        var total = current.Total - (previous?.Total ?? 0);
        return total == 0 ? 0 : Math.Clamp((1.0 - (double)idle / total) * 100.0, 0, 100);
    }

    // /proc/meminfo: "MemTotal:       16314276 kB"
    private Dictionary<string, long> ReadMemInfo()
    {
        var result = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var line in File.ReadLines(ProcFile("meminfo")))
        {
            var colon = line.IndexOf(':');
            if (colon <= 0) continue;

            var parts = line[(colon + 1)..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0 || !long.TryParse(parts[0], CultureInfo.InvariantCulture, out var value)) continue;

            var multiplier = parts.Length > 1 && parts[1] == "kB" ? 1024L : 1L;
            result[line[..colon]] = value * multiplier;
        }
        return result;
    }

    // /proc/uptime: "350735.47 234388.90"
    private TimeSpan ReadUptime()
    {
        var first = File.ReadAllText(ProcFile("uptime")).Split(' ')[0];
        return TimeSpan.FromSeconds(double.Parse(first, CultureInfo.InvariantCulture));
    }

    // /proc/loadavg: "0.52 0.58 0.59 1/389 12345"
    private (double, double, double) ReadLoadAvg()
    {
        var p = File.ReadAllText(ProcFile("loadavg")).Split(' ');
        return (Parse(p[0]), Parse(p[1]), Parse(p[2]));

        static double Parse(string s) => double.Parse(s, CultureInfo.InvariantCulture);
    }

    private readonly record struct CpuTimes(ulong Idle, ulong Total);
}

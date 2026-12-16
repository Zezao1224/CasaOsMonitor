using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;

namespace CasaOSMon.Monitoring;

public interface INasReader
{
    bool Enabled { get; }
    NasSnapshot Read();
}

/// <summary>
/// Lê capacidade, tráfego e latência do NAS (compartilhamento SMB/CIFS) montado em <see cref="NasOptions.Path"/>.
/// O tráfego vem de /proc/fs/cifs/Stats. Pode travar se o NAS cair: por isso o NasMonitor chama com timeout.
/// </summary>
public sealed partial class NasReader(IOptions<MonitorOptions> options) : INasReader
{
    private readonly MonitorOptions _opt = options.Value;
    private (ulong Read, ulong Write, long Ticks)? _previous;

    public bool Enabled => !string.IsNullOrWhiteSpace(_opt.Nas.Path);

    public NasSnapshot Read()
    {
        var nas = _opt.Nas;
        if (!Directory.Exists(nas.Path))
            return NasSnapshot.Failed(nas, NasState.NotConfigured,
                $"A pasta {nas.Path} não existe no container. Confira o NAS_PATH no .env.");

        var mount = MountInfo.Find("/proc/self/mountinfo", nas.Path);

        // statfs vai até o servidor do NAS, então o tempo dele serve como latência.
        var drive = new DriveInfo(nas.Path);
        var stopwatch = Stopwatch.StartNew();
        var total = drive.TotalSize;
        stopwatch.Stop();

        var (read, write) = Rates(mount);

        return new NasSnapshot(
            Timestamp: DateTimeOffset.Now,
            Label: nas.Label,
            Path: nas.Path,
            State: NasState.Online,
            FsType: mount?.FsType,
            Source: mount?.Source,
            TotalBytes: total,
            UsedBytes: total - drive.TotalFreeSpace,
            FreeBytes: drive.AvailableFreeSpace,
            ReadBytesPerSec: read,
            WriteBytesPerSec: write,
            LatencyMs: stopwatch.Elapsed.TotalMilliseconds);
    }

    private (double? Read, double? Write) Rates(MountEntry? mount)
    {
        var counters = mount?.FsType is "cifs" or "smb3" ? CifsCounters(mount.Source) : null;
        if (counters is not { } now)
        {
            _previous = null;
            return (null, null); // não é SMB, ou o kernel não informa os bytes
        }

        var ticks = Stopwatch.GetTimestamp();
        var previous = _previous;
        _previous = (now.Read, now.Write, ticks);

        // Primeira leitura, ou contadores zerados (remontagem): ainda não dá para calcular.
        if (previous is not { } p || now.Read < p.Read || now.Write < p.Write) return (0, 0);

        var seconds = Stopwatch.GetElapsedTime(p.Ticks, ticks).TotalSeconds;
        return ((now.Read - p.Read) / seconds, (now.Write - p.Write) / seconds);
    }

    // /proc/fs/cifs/Stats:
    //   1) \\192.168.0.5\dados
    //   SMBs: 1234
    //   Bytes read: 5678  Bytes written: 910
    private (ulong Read, ulong Write)? CifsCounters(string source)
    {
        var file = Path.Combine(_opt.ProcPath, "fs/cifs/Stats");
        if (!File.Exists(file)) return null;

        var wanted = NormalizeShare(source);
        var inShare = false;
        foreach (var line in File.ReadLines(file))
        {
            var share = ShareLine().Match(line);
            if (share.Success)
            {
                inShare = NormalizeShare(share.Groups[1].Value) == wanted;
                continue;
            }

            var bytes = CifsBytesLine().Match(line);
            if (inShare && bytes.Success) return (ParseU(bytes.Groups[1].Value), ParseU(bytes.Groups[2].Value));
        }
        return null;
    }

    private static string NormalizeShare(string s) => s.Replace('\\', '/').TrimEnd('/').ToLowerInvariant();

    private static ulong ParseU(string s) => ulong.Parse(s, CultureInfo.InvariantCulture);

    [GeneratedRegex(@"^\d+\)\s+(\S+)")]
    private static partial Regex ShareLine();

    [GeneratedRegex(@"Bytes read:\s*(\d+)\s+Bytes written:\s*(\d+)")]
    private static partial Regex CifsBytesLine();
}

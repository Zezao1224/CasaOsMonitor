namespace CasaOSMon.Monitoring;

public sealed class SimulatedNasReader : INasReader
{
    private const long GB = 1024L * 1024 * 1024;
    private const long MB = 1024L * 1024;

    private double _read = 20 * MB;
    private double _write = 4 * MB;

    public bool Enabled => true;

    public NasSnapshot Read()
    {
        _read = Math.Clamp(_read + (Random.Shared.NextDouble() * 2 - 1) * 15 * MB, 0, 110 * MB);
        _write = Math.Clamp(_write + (Random.Shared.NextDouble() * 2 - 1) * 6 * MB, 0, 60 * MB);

        return new NasSnapshot(
            Timestamp: DateTimeOffset.Now,
            Label: "NAS",
            Path: "/host/nas",
            State: NasState.Online,
            FsType: "cifs",
            Source: "//192.168.0.5/Public",
            TotalBytes: 3726 * GB,
            UsedBytes: 2416 * GB,
            FreeBytes: 1310 * GB,
            ReadBytesPerSec: _read,
            WriteBytesPerSec: _write,
            LatencyMs: 1.5 + Random.Shared.NextDouble() * 6,
            Simulated: true);
    }
}

using System.Globalization;
using System.Text.RegularExpressions;

namespace CasaOSMon.Monitoring;

public enum CpuVendor { Unknown, Intel, Amd }

/// <param name="PhysicalCores">Núcleos físicos (null se o cpuinfo não informar).</param>
/// <param name="Threads">Processadores lógicos (o que o /proc/stat lista como cpu0, cpu1...).</param>
public sealed record CpuInfo(CpuVendor Vendor, string Model, int? PhysicalCores, int Threads)
{
    public bool HasSmt => PhysicalCores is { } p && p < Threads;

    public static readonly CpuInfo Unknown = new(CpuVendor.Unknown, "Processador", null, 0);
}

/// <param name="Mhz">Frequência atual do núcleo, quando o kernel informa.</param>
public sealed record CoreUsage(int Index, double Percent, double? Mhz);

/// <summary>Lê /proc/cpuinfo. Formato: blocos "chave : valor" separados por linha em branco, um por processador lógico.</summary>
public static partial class CpuInfoReader
{
    public static (CpuInfo Info, double?[] Mhz) Read(string cpuInfoFile)
    {
        string? vendorId = null, model = null;
        int? coresPerSocket = null;
        var sockets = new HashSet<string>();
        var mhz = new List<double?>();

        foreach (var line in File.ReadLines(cpuInfoFile))
        {
            var colon = line.IndexOf(':');
            if (colon <= 0) continue;
            var key = line[..colon].Trim();
            var value = line[(colon + 1)..].Trim();

            switch (key)
            {
                case "processor":
                    mhz.Add(null);
                    break;
                case "vendor_id":
                    vendorId ??= value;
                    break;
                case "model name":
                    model ??= value;
                    break;
                case "cpu cores":
                    coresPerSocket ??= int.TryParse(value, CultureInfo.InvariantCulture, out var c) ? c : null;
                    break;
                case "physical id":
                    sockets.Add(value);
                    break;
                case "cpu MHz" when mhz.Count > 0:
                    mhz[^1] = double.TryParse(value, CultureInfo.InvariantCulture, out var f) ? f : null;
                    break;
            }
        }

        var vendor = vendorId switch
        {
            "GenuineIntel" => CpuVendor.Intel,
            "AuthenticAMD" => CpuVendor.Amd,
            _ => CpuVendor.Unknown,
        };

        var physical = coresPerSocket is { } perSocket ? perSocket * Math.Max(1, sockets.Count) : (int?)null;
        var name = Clean(model ?? "Processador");

        return (new CpuInfo(vendor, name, physical, mhz.Count), mhz.ToArray());
    }

    /// <summary>"Intel(R) Core(TM) i5-8500T CPU @ 2.10GHz" → "Intel Core i5-8500T @ 2.10GHz"</summary>
    internal static string Clean(string model) =>
        Spaces().Replace(Marks().Replace(model, ""), " ").Replace(" CPU @", " @").Trim();

    [GeneratedRegex(@"\((R|TM|tm|r)\)")]
    private static partial Regex Marks();

    [GeneratedRegex(@"\s{2,}")]
    private static partial Regex Spaces();
}

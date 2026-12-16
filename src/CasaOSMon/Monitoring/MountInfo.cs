namespace CasaOSMon.Monitoring;

public sealed record MountEntry(string MountPoint, string FsType, string Source);

public static class MountInfo
{
    /// <summary>
    /// Procura a montagem que contém <paramref name="path"/> no arquivo mountinfo.
    /// Formato: "36 35 0:52 / /host/nas ro,relatime shared:1 - cifs //192.168.0.5/Public rw,vers=3.0"
    /// </summary>
    public static MountEntry? Find(string mountInfoFile, string path)
    {
        var target = path.TrimEnd('/');
        MountEntry? best = null;

        foreach (var line in File.ReadLines(mountInfoFile))
        {
            var separator = line.IndexOf(" - ", StringComparison.Ordinal);
            if (separator < 0) continue;

            var left = line[..separator].Split(' ');
            var right = line[(separator + 3)..].Split(' ');
            if (left.Length < 5 || right.Length < 2) continue;

            // O kernel escreve espaço como \040.
            var mountPoint = left[4].Replace(@"\040", " ").TrimEnd('/');
            if (mountPoint != target && !target.StartsWith(mountPoint + "/", StringComparison.Ordinal)) continue;

            // Fica com a mais específica; em empate, a última (montagens posteriores ocultam as anteriores).
            if (best is null || mountPoint.Length >= best.MountPoint.Length)
                best = new MountEntry(mountPoint, right[0], right[1].Replace(@"\040", " "));
        }

        return best;
    }
}

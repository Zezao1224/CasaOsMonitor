namespace CasaOSMon.Monitoring;

internal static class DiskReader
{
    public static IReadOnlyList<DiskUsage> Read(IEnumerable<DiskOptions> disks) =>
        MergeSameFilesystem(disks
            .Where(d => !string.IsNullOrWhiteSpace(d.Path))
            .Select(ReadOne)
            .ToList());

    private static DiskUsage ReadOne(DiskOptions d)
    {
        var label = string.IsNullOrWhiteSpace(d.Label) ? d.Path : d.Label;
        try
        {
            if (!Directory.Exists(d.Path))
                return new DiskUsage(label, d.Path, 0, 0, 0, "Caminho não encontrado");

            // No Linux, DriveInfo faz statfs() no caminho, então funciona em qualquer pasta montada.
            return DiskUsage.FromDrive(label, d.Path, new DriveInfo(d.Path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return new DiskUsage(label, d.Path, 0, 0, 0, ex.Message);
        }
    }

    /// <summary>
    /// Pastas no mesmo disco (ex.: /DATA dentro do disco do sistema) dão os mesmos números.
    /// Em vez de dois cards iguais, junta num só: "Sistema · DATA".
    /// </summary>
    private static IReadOnlyList<DiskUsage> MergeSameFilesystem(List<DiskUsage> disks)
    {
        var result = new List<DiskUsage>();
        foreach (var disk in disks)
        {
            var same = disk.Available
                ? result.FindIndex(r => r.Available && SameFilesystem(r, disk))
                : -1;

            if (same < 0) result.Add(disk);
            else result[same] = result[same] with { Label = $"{result[same].Label} · {disk.Label}" };
        }
        return result;
    }

    // Mesmo tamanho total e mesmo espaço livre (tolerância de 0,01% para escrita entre as duas leituras).
    private static bool SameFilesystem(DiskUsage a, DiskUsage b) =>
        a.TotalBytes == b.TotalBytes &&
        Math.Abs(a.FreeBytes - b.FreeBytes) <= a.TotalBytes / 10_000;
}

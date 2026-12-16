namespace CasaOSMon.Monitoring;

public static class Format
{
    private static readonly string[] Units = ["B", "KB", "MB", "GB", "TB", "PB"];

    public static string Bytes(long bytes)
    {
        double value = bytes;
        var unit = 0;
        while (Math.Abs(value) >= 1024 && unit < Units.Length - 1)
        {
            value /= 1024;
            unit++;
        }
        return unit == 0 ? $"{value:0} {Units[unit]}" : $"{value:0.#} {Units[unit]}";
    }

    public static string Rate(double? bytesPerSecond) =>
        bytesPerSecond is { } v ? $"{Bytes((long)v)}/s" : "—";

    public static string Milliseconds(double? ms) =>
        ms is not { } v ? "—" : v < 10 ? $"{v:0.0} ms" : $"{v:0} ms";

    public static string Duration(TimeSpan t) =>
        t.TotalDays >= 1 ? $"{(int)t.TotalDays}d {t.Hours}h {t.Minutes}m"
        : t.TotalHours >= 1 ? $"{t.Hours}h {t.Minutes}m"
        : $"{t.Minutes}m {t.Seconds}s";
}

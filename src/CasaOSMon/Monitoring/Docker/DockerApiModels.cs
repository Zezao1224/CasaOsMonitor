using System.Text.Json.Serialization;

namespace CasaOSMon.Monitoring.Docker;

// Só os campos usados. A API do Docker usa PascalCase na lista/inspect e snake_case nas estatísticas.

internal sealed record ContainerListItem(
    string Id,
    string[]? Names,
    string? Image,
    string? State,
    string? Status,
    Dictionary<string, string>? Labels);

internal sealed record ContainerInspect(int RestartCount, InspectState? State);

internal sealed record InspectState(
    string? Status,
    int ExitCode,
    [property: JsonPropertyName("OOMKilled")] bool OomKilled,
    DateTimeOffset StartedAt,
    DateTimeOffset FinishedAt);

internal sealed record ContainerStats(
    [property: JsonPropertyName("cpu_stats")] CpuStats? CpuStats,
    [property: JsonPropertyName("memory_stats")] MemoryStats? MemoryStats);

internal sealed record CpuStats(
    [property: JsonPropertyName("cpu_usage")] CpuUsage? CpuUsage,
    [property: JsonPropertyName("system_cpu_usage")] ulong SystemCpuUsage);

internal sealed record CpuUsage(
    [property: JsonPropertyName("total_usage")] ulong TotalUsage);

internal sealed record MemoryStats(
    [property: JsonPropertyName("usage")] ulong Usage,
    [property: JsonPropertyName("stats")] Dictionary<string, ulong>? Stats);

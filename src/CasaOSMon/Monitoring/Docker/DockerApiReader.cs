using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;

namespace CasaOSMon.Monitoring.Docker;

public interface IDockerReader
{
    bool Enabled { get; }
    Task<ContainersSnapshot> ReadAsync(CancellationToken ct);
}

/// <summary>
/// Lê a API do Docker (via docker-socket-proxy, só GET). A cada ciclo: lista os containers e,
/// para cada um, o inspect (horário de início, reinícios) e, se estiver rodando, uma amostra de CPU/memória.
/// Só o DockerMonitor chama.
/// </summary>
public sealed partial class DockerApiReader(
    IHttpClientFactory httpFactory,
    IOptions<MonitorOptions> options,
    ILogger<DockerApiReader> logger) : IDockerReader
{
    public const string HttpClientName = "docker";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly DockerOptions _opt = options.Value.Docker;
    private readonly Dictionary<string, CpuSample> _cpu = new();

    public bool Enabled => !string.IsNullOrWhiteSpace(_opt.Url);

    public async Task<ContainersSnapshot> ReadAsync(CancellationToken ct)
    {
        var http = httpFactory.CreateClient(HttpClientName);

        List<ContainerListItem> list;
        try
        {
            list = await http.GetFromJsonAsync<List<ContainerListItem>>("containers/json?all=true", Json, ct) ?? [];
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            logger.LogWarning("Não consegui ler a lista de containers: {Message}", ex.Message);
            return new ContainersSnapshot(DateTimeOffset.Now, [], $"Sem acesso ao Docker ({_opt.Url}): {ex.Message}");
        }

        var containers = await Task.WhenAll(list.Select(item => BuildAsync(http, item, ct)));

        // Esquece containers que sumiram.
        var ids = list.Select(c => c.Id).ToHashSet();
        foreach (var gone in _cpu.Keys.Where(k => !ids.Contains(k)).ToList()) _cpu.Remove(gone);

        var ordered = containers
            .OrderBy(c => c.Group)
            .ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        return new ContainersSnapshot(DateTimeOffset.Now, ordered);
    }

    private async Task<ContainerInfo> BuildAsync(HttpClient http, ContainerListItem item, CancellationToken ct)
    {
        var state = item.State ?? "unknown";
        var status = item.Status ?? "";
        var running = state == "running";

        var inspectTask = GetAsync<ContainerInspect>(http, $"containers/{item.Id}/json", ct);
        // one-shot=true responde na hora (sem esperar 1s pela segunda amostra); a variação de CPU calculamos aqui.
        var statsTask = running
            ? GetAsync<ContainerStats>(http, $"containers/{item.Id}/stats?stream=false&one-shot=true", ct)
            : Task.FromResult<ContainerStats?>(null);
        var inspect = await inspectTask;
        var stats = await statsTask;

        int? exitCode = inspect?.State?.ExitCode;
        var exited = ExitedLine().Match(status);
        if (exited.Success) exitCode = int.Parse(exited.Groups[1].Value);

        return new ContainerInfo(
            Id: item.Id,
            Name: item.Names?.FirstOrDefault()?.TrimStart('/') ?? item.Id[..12],
            Image: item.Image ?? "",
            Project: item.Labels?.GetValueOrDefault("com.docker.compose.project"),
            State: state,
            DockerStatus: status,
            Health: ParseHealth(status),
            ExitCode: state == "exited" ? exitCode : null,
            OomKilled: inspect?.State?.OomKilled ?? false,
            StartedAt: ValidDate(inspect?.State?.StartedAt),
            FinishedAt: ValidDate(inspect?.State?.FinishedAt),
            RestartCount: inspect?.RestartCount ?? 0,
            CpuPercent: stats is null ? null : CpuPercent(item.Id, stats),
            MemoryBytes: stats?.MemoryStats is { } m ? MemoryUsed(m) : null);
    }

    // Sem resposta, o container aparece mesmo assim, só sem esses detalhes.
    private static async Task<T?> GetAsync<T>(HttpClient http, string path, CancellationToken ct) where T : class
    {
        try
        {
            return await http.GetFromJsonAsync<T>(path, Json, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            return null;
        }
    }

    private double? CpuPercent(string id, ContainerStats stats)
    {
        if (stats.CpuStats is not { CpuUsage: { } usage } cpu || cpu.SystemCpuUsage == 0) return null;

        var current = new CpuSample(usage.TotalUsage, cpu.SystemCpuUsage);
        CpuSample? previous;
        lock (_cpu)
        {
            _cpu.TryGetValue(id, out previous);
            _cpu[id] = current;
        }

        if (previous is null || current.System <= previous.System || current.Container < previous.Container)
            return null;

        // system_cpu_usage soma todos os núcleos, então isso já é "% do servidor".
        var percent = (double)(current.Container - previous.Container) / (current.System - previous.System) * 100;
        return Math.Clamp(percent, 0, 100);
    }

    // Igual ao "docker stats": desconta o cache de arquivos (inactive_file).
    private static long MemoryUsed(MemoryStats m)
    {
        var cache = m.Stats?.GetValueOrDefault("inactive_file")      // cgroup v2
                    ?? m.Stats?.GetValueOrDefault("total_inactive_file") // cgroup v1
                    ?? 0;
        return (long)(m.Usage > cache ? m.Usage - cache : m.Usage);
    }

    private static ContainerHealth ParseHealth(string status) =>
        status.Contains("(unhealthy)", StringComparison.Ordinal) ? ContainerHealth.Unhealthy
        : status.Contains("(healthy)", StringComparison.Ordinal) ? ContainerHealth.Healthy
        : status.Contains("health: starting", StringComparison.Ordinal) ? ContainerHealth.Starting
        : ContainerHealth.None;

    // O Docker usa 0001-01-01 para "nunca".
    private static DateTimeOffset? ValidDate(DateTimeOffset? d) => d is { Year: > 1 } ? d : null;

    [GeneratedRegex(@"^Exited \((-?\d+)\)")]
    private static partial Regex ExitedLine();

    private sealed record CpuSample(ulong Container, ulong System);
}

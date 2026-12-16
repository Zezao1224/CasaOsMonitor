using System.Net.Http.Headers;
using System.Text.Json;
using CasaOSMon.Monitoring;
using Microsoft.Extensions.Options;

namespace CasaOSMon.Movies;

public sealed record Movie(string Title, string? PosterUrl, string? Year, double Rating, string? Overview = null);

public sealed record MoviesSnapshot(IReadOnlyList<Movie> Movies, string? Error = null);

/// <summary>
/// Busca filmes no TMDB a cada RefreshMinutes (padrão 30 min) e guarda a última resposta.
/// Com ListId, os filmes da lista; sem, os populares. Sem token: desligado, ou dados de demonstração no modo simulado.
/// </summary>
public sealed class MoviesService(
    bool simulate,
    IHttpClientFactory httpFactory,
    IOptions<MonitorOptions> options,
    ILogger<MoviesService> logger) : BackgroundService
{
    public const string HttpClientName = "tmdb";
    // w500: o pôster aparece grande no carrossel.
    private const string PosterBase = "https://image.tmdb.org/t/p/w500";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
    };

    private readonly TmdbOptions _opt = options.Value.Tmdb;
    private bool HasToken => !string.IsNullOrWhiteSpace(_opt.Token);

    public bool Enabled => HasToken || simulate;
    public MoviesSnapshot? Snapshot { get; private set; }
    public event Action? Changed;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!HasToken)
        {
            if (simulate) Set(new MoviesSnapshot(Demo));
            else logger.LogInformation("Filmes desligado (Monitor:Tmdb:Token vazio).");
            return;
        }

        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(Math.Max(5, _opt.RefreshMinutes)));
        do
        {
            try
            {
                Set(new MoviesSnapshot(await FetchAsync(stoppingToken)));
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning("Falha ao buscar filmes no TMDB: {Message}", ex.Message);
                Set(new MoviesSnapshot([], ex.Message));
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task<IReadOnlyList<Movie>> FetchAsync(CancellationToken ct)
    {
        var path = string.IsNullOrWhiteSpace(_opt.ListId)
            ? "https://api.themoviedb.org/3/movie/popular?language=pt-BR"
            : $"https://api.themoviedb.org/3/list/{Uri.EscapeDataString(_opt.ListId.Trim())}?language=pt-BR";

        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _opt.Token.Trim());
        using var response = await httpFactory.CreateClient(HttpClientName).SendAsync(request, ct);
        var body = await response.Content.ReadAsStringAsync(ct);

        if (!response.IsSuccessStatusCode)
        {
            // O TMDB explica o erro em status_message (ex.: token inválido).
            string? message = null;
            try { message = JsonSerializer.Deserialize<TmdbPage>(body, Json)?.StatusMessage; } catch (JsonException) { }
            throw new HttpRequestException($"TMDB respondeu {(int)response.StatusCode}: {message ?? response.ReasonPhrase}");
        }

        var page = JsonSerializer.Deserialize<TmdbPage>(body, Json);
        return (page?.Results ?? page?.Items ?? []).Select(ToMovie).ToArray();
    }

    // Único ponto de JSON do TMDB → Movie. Listas podem ter séries, que usam name e first_air_date.
    private static Movie ToMovie(TmdbItem i) => new(
        Title: i.Title ?? i.Name ?? "Sem título",
        PosterUrl: string.IsNullOrEmpty(i.PosterPath) ? null : PosterBase + i.PosterPath,
        Year: (i.ReleaseDate ?? i.FirstAirDate) is { Length: >= 4 } date ? date[..4] : null,
        Rating: i.VoteAverage,
        Overview: string.IsNullOrWhiteSpace(i.Overview) ? null : i.Overview.Trim());

    private void Set(MoviesSnapshot snapshot)
    {
        Snapshot = snapshot;
        Changed?.Invoke();
    }

    // Filmes fictícios para ver o widget sem token (modo simulado). Pôsteres são retângulos coloridos;
    // os dois últimos testam o placeholder (sem pôster e pôster quebrado).
    private static readonly Movie[] Demo =
    [
        new("Luz do Quintal", Color("3d6f9e"), "2024", 7.8,
            "Num verão sem fim, dois irmãos descobrem que a luz do quintal da avó só acende quando alguém mente."),
        new("Rodovia Azul", Color("8e4a63"), "2023", 6.9,
            "Uma motorista de aplicativo aceita uma corrida de 900 km e percebe, no meio da estrada, que o passageiro conhece o seu passado."),
        new("Café às Seis", Color("6b5b2e"), "2025", 8.2,
            "Todo dia, às seis da manhã, a mesma mesa da padaria recebe um bilhete diferente. A dona da padaria decide descobrir quem escreve."),
        new("O Último Servidor", Color("2f6b55"), "2022", 5.4,
            "Quando a última cópia da internet fica num servidor esquecido no porão, um técnico aposentado precisa mantê-lo ligado por mais uma noite."),
        new("Noite no Homelab", Color("4b3f7a"), "2021", 7.1),
        new("Sem Pôster", null, "2020", 6.0, "Um filme sem pôster, para testar o placeholder."),
        new("Pôster Quebrado", "/demo-poster-inexistente.jpg", "2019", 4.3, "Um pôster que não carrega, para testar o placeholder."),
    ];

    private static string Color(string hex) =>
        $"data:image/svg+xml,<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 2 3'><rect width='2' height='3' fill='%23{hex}'/></svg>";

    private sealed record TmdbPage(List<TmdbItem>? Results, List<TmdbItem>? Items, string? StatusMessage);

    private sealed record TmdbItem(
        string? Title, string? Name, string? PosterPath, string? ReleaseDate, string? FirstAirDate, double VoteAverage,
        string? Overview);
}

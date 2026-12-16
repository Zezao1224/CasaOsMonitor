namespace CasaOSMon.Monitoring;

public sealed class MonitorOptions
{
    public const string Section = "Monitor";

    /// <summary>Nome exibido no topo do painel.</summary>
    public string DisplayName { get; set; } = Environment.MachineName;

    /// <summary>Caminho do /proc do host. No container: /host/proc.</summary>
    public string ProcPath { get; set; } = "/proc";

    /// <summary>Intervalo entre leituras, em segundos.</summary>
    public int IntervalSeconds { get; set; } = 3;

    /// <summary>Quantas leituras manter em memória para os gráficos.</summary>
    public int HistorySize { get; set; } = 200;

    /// <summary>
    /// Força dados simulados. Se null, simula automaticamente quando o /proc não existe
    /// (por exemplo, rodando no Windows durante o desenvolvimento).
    /// </summary>
    public bool? Simulate { get; set; }

    public List<DiskOptions> Disks { get; set; } = [];

    public NasOptions Nas { get; set; } = new();

    public DockerOptions Docker { get; set; } = new();

    public SpotifyOptions Spotify { get; set; } = new();

    public TmdbOptions Tmdb { get; set; } = new();
}

public sealed class TmdbOptions
{
    /// <summary>"API Read Access Token" do TMDB (Settings → API). Vazio = widget desligado. É segredo.</summary>
    public string Token { get; set; } = "";

    /// <summary>ID de uma lista do TMDB. Vazio = filmes populares.</summary>
    public string ListId { get; set; } = "";

    public int RefreshMinutes { get; set; } = 30;
}

public sealed class SpotifyOptions
{
    /// <summary>Client ID do app criado em developer.spotify.com. Vazio = widget mostra como configurar.</summary>
    public string ClientId { get; set; } = "";

    /// <summary>Tem que ser idêntico ao cadastrado no app do Spotify. Não precisa existir nada nesse endereço.</summary>
    public string RedirectUri { get; set; } = "http://127.0.0.1:8888/callback";

    /// <summary>Onde guardar a sessão (refresh token). No container: volume em /app/data.</summary>
    public string TokenFile { get; set; } = Path.Combine(AppContext.BaseDirectory, "data", "spotify.json");

    public int PollSeconds { get; set; } = 5;
}

public sealed class DockerOptions
{
    /// <summary>Endereço da API do Docker (o socket-proxy). Vazio = desligado.</summary>
    public string Url { get; set; } = "";

    public int TimeoutSeconds { get; set; } = 5;
}

public sealed class NasOptions
{
    public string Label { get; set; } = "NAS";

    /// <summary>Pasta do NAS dentro deste container (no compose: /host/nas). Vazio = desligado.</summary>
    public string Path { get; set; } = "";

    /// <summary>Se o NAS não responder nesse tempo, aparece como "sem resposta".</summary>
    public int TimeoutSeconds { get; set; } = 10;
}

public sealed class DiskOptions
{
    public string Label { get; set; } = "";
    public string Path { get; set; } = "";
}

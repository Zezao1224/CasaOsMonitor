using System.Buffers.Text;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CasaOSMon.Monitoring;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;

namespace CasaOSMon.Spotify;

/// <summary>
/// Uma conta do Spotify conectada ao servidor, compartilhada por quem abrir o painel.
///
/// Login: Authorization Code com PKCE (não precisa de client secret). O Spotify só aceita voltar para HTTPS
/// ou 127.0.0.1, então o redirect aponta para http://127.0.0.1:8888/callback, que dá erro no navegador;
/// a pessoa copia esse endereço (com o ?code=) e cola no painel. Isso só acontece uma vez:
/// o refresh token fica salvo em <see cref="SpotifyOptions.TokenFile"/>.
///
/// Depois disso, lê o player a cada <see cref="SpotifyOptions.PollSeconds"/> e manda os comandos
/// (pausar, tocar, próxima, anterior), que exigem conta Premium.
/// </summary>
public sealed class SpotifyService : BackgroundService, ISpotifyPlayer
{
    public const string HttpClientName = "spotify";

    private const string AccountsUrl = "https://accounts.spotify.com/";
    private const string ApiUrl = "https://api.spotify.com/v1/";
    private const string Scopes = "user-read-playback-state user-modify-playback-state user-read-currently-playing";
    private static readonly TimeSpan LoginTimeout = TimeSpan.FromMinutes(15);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
    };

    private readonly IHttpClientFactory _httpFactory;
    private readonly ILogger<SpotifyService> _logger;
    private readonly SpotifyOptions _opt;
    private readonly SemaphoreSlim _tokenLock = new(1, 1);

    private string? _refreshToken;
    private string? _accessToken;
    private DateTimeOffset _accessExpiresAt;
    private PendingLogin? _pending;
    private DateTimeOffset _pausedUntil; // o Spotify pediu para esperar (429)

    public SpotifyService(IHttpClientFactory httpFactory, IOptions<MonitorOptions> options, ILogger<SpotifyService> logger)
    {
        _httpFactory = httpFactory;
        _logger = logger;
        _opt = options.Value.Spotify;

        if (string.IsNullOrWhiteSpace(_opt.ClientId))
        {
            State = new SpotifyState(SpotifyStatus.NotConfigured);
        }
        else if (LoadSession() is { } saved)
        {
            _refreshToken = saved.RefreshToken;
            State = new SpotifyState(SpotifyStatus.Connected, saved.DisplayName);
        }
        else
        {
            State = new SpotifyState(SpotifyStatus.LoggedOut);
        }
    }

    public SpotifyState State { get; private set; }
    public string RedirectUri => _opt.RedirectUri;
    public event Action? Changed;

    // ---------- leitura do player ----------

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (State.Status == SpotifyStatus.NotConfigured)
        {
            _logger.LogInformation("Spotify desligado (Monitor:Spotify:ClientId vazio).");
            return;
        }

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Math.Max(2, _opt.PollSeconds)));
        do
        {
            if (_refreshToken is not null && DateTimeOffset.Now >= _pausedUntil)
                await RefreshPlaybackAsync(stoppingToken);
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task RefreshPlaybackAsync(CancellationToken ct)
    {
        try
        {
            using var response = await ApiAsync(HttpMethod.Get, "me/player?additional_types=episode", ct);
            if (response is null || response.StatusCode == HttpStatusCode.TooManyRequests) return;

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("Spotify respondeu {Status} ao ler o player: {Body}",
                    (int)response.StatusCode, await response.Content.ReadAsStringAsync(ct));
                SetState(State with { Playback = null, Problem = ExplainError(response.StatusCode) });
                return;
            }

            // 204 = nenhum aparelho com o Spotify aberto.
            var player = response.StatusCode == HttpStatusCode.NoContent
                ? null
                : await response.Content.ReadFromJsonAsync<PlayerResponse>(Json, ct);
            SetState(State with { Status = SpotifyStatus.Connected, Playback = player is null ? null : Map(player), Problem = null });
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException
                                       || (ex is TaskCanceledException && !ct.IsCancellationRequested))
        {
            _logger.LogWarning("Falha ao ler o player do Spotify: {Message}", ex.Message);
        }
    }

    private static string ExplainError(HttpStatusCode status) => status switch
    {
        HttpStatusCode.Forbidden =>
            "O Spotify não liberou sua conta para este app (erro 403). No developer.spotify.com/dashboard, abra o app → " +
            "User Management e adicione o nome e o e-mail da sua conta do Spotify. Depois clique em Sair e entre de novo.",
        HttpStatusCode.Unauthorized => "O Spotify não aceitou a sessão (erro 401). Clique em Sair e entre de novo.",
        _ => $"Não consegui ler o player do Spotify (erro {(int)status}).",
    };

    private static SpotifyPlayback Map(PlayerResponse p)
    {
        SpotifyTrack? track = null;
        if (p.Item is { } item)
        {
            var images = item.Album?.Images ?? item.Images ?? item.Show?.Images; // música ou episódio de podcast
            track = new SpotifyTrack(
                Title: item.Name ?? "Sem título",
                Artists: item.Artists is { Length: > 0 } a ? string.Join(", ", a.Select(x => x.Name)) : item.Show?.Name ?? "",
                Album: item.Album?.Name,
                // A imagem mais próxima de 300 px: nítida no widget sem baixar a de 640 px.
                ImageUrl: images?.OrderBy(i => Math.Abs((i.Width ?? 300) - 300)).FirstOrDefault()?.Url,
                DurationMs: item.DurationMs,
                Url: item.ExternalUrls?.Spotify);
        }

        var disallows = p.Actions?.Disallows?.Where(d => d.Value).Select(d => d.Key).ToHashSet() ?? [];
        return new SpotifyPlayback(p.IsPlaying, track, p.ProgressMs ?? 0, p.Device?.Name, DateTimeOffset.Now, disallows);
    }

    // ---------- login ----------

    public string BeginLogin()
    {
        var verifier = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(64));
        var challenge = Base64Url.EncodeToString(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        var state = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(16));
        _pending = new PendingLogin(state, verifier, DateTimeOffset.Now);

        var url = QueryHelpers.AddQueryString(AccountsUrl + "authorize", new Dictionary<string, string?>
        {
            ["client_id"] = _opt.ClientId,
            ["response_type"] = "code",
            ["redirect_uri"] = _opt.RedirectUri,
            ["code_challenge_method"] = "S256",
            ["code_challenge"] = challenge,
            ["state"] = state,
            ["scope"] = Scopes,
        });

        SetState(State with { Status = SpotifyStatus.WaitingForCode, LoginUrl = url, MessageUntil = default });
        return url;
    }

    public void CancelLogin()
    {
        _pending = null;
        SetState(new SpotifyState(SpotifyStatus.LoggedOut));
    }

    public async Task<bool> CompleteLoginAsync(string pastedUrl)
    {
        var text = pastedUrl.Trim();
        var queryStart = text.IndexOf('?');
        if (queryStart < 0)
            return Fail($"Cole o endereço inteiro da barra do navegador, que começa com {_opt.RedirectUri}?code=");

        var query = QueryHelpers.ParseQuery(text[queryStart..]);
        if (query.TryGetValue("error", out var error))
            return Fail(error == "access_denied" ? "O acesso foi recusado na tela do Spotify." : $"O Spotify recusou o login: {error}");

        if (!query.TryGetValue("code", out var code) || !query.TryGetValue("state", out var state))
            return Fail("Esse endereço não tem o código do Spotify (?code=…). Confira se copiou a linha inteira.");

        var pending = _pending;
        if (pending is null || state != pending.State || DateTimeOffset.Now - pending.CreatedAt > LoginTimeout)
            return Fail("Esse link é de um pedido de login antigo. Clique em \"Gerar novo link\" e tente de novo.");

        try
        {
            var token = await PostTokenAsync(new Dictionary<string, string>
            {
                ["grant_type"] = "authorization_code",
                ["code"] = code!,
                ["redirect_uri"] = _opt.RedirectUri,
                ["client_id"] = _opt.ClientId,
                ["code_verifier"] = pending.Verifier,
            }, CancellationToken.None);

            _pending = null;
            UseToken(token);
            var name = await FetchDisplayNameAsync();

            SetState(new SpotifyState(SpotifyStatus.Connected, name));
            SaveSession(name); // depois do SetState, para um aviso de falha ao salvar não ser apagado
            _logger.LogInformation("Spotify conectado como {Name}", name);
            await RefreshPlaybackAsync(CancellationToken.None); // mostra a música já, sem esperar o próximo ciclo
            return true;
        }
        catch (SpotifyAuthException ex)
        {
            _logger.LogWarning("Falha no login do Spotify: {Message}", ex.Message);
            return Fail(ex.IsInvalidGrant
                ? "O código já foi usado ou expirou. Clique em \"Gerar novo link\" e faça o login de novo."
                : $"O Spotify recusou o login ({ex.Status}). Confira o Client ID e o Redirect URI do app.");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return Fail("Sem conexão com o Spotify. Tente de novo.");
        }

        bool Fail(string message)
        {
            Flash(message);
            return false;
        }
    }

    public Task LogoutAsync()
    {
        _pending = null;
        _refreshToken = null;
        _accessToken = null;
        DeleteSession();
        SetState(new SpotifyState(SpotifyStatus.LoggedOut));
        return Task.CompletedTask;
    }

    // ---------- comandos ----------

    public Task TogglePlayAsync() =>
        CommandAsync(HttpMethod.Put, State.Playback?.IsPlaying == true ? "me/player/pause" : "me/player/play");

    public Task NextAsync() => CommandAsync(HttpMethod.Post, "me/player/next");
    public Task PreviousAsync() => CommandAsync(HttpMethod.Post, "me/player/previous");

    private async Task CommandAsync(HttpMethod method, string path)
    {
        try
        {
            using var response = await ApiAsync(method, path, CancellationToken.None);
            if (response is null) return;

            if (!response.IsSuccessStatusCode)
            {
                Flash(response.StatusCode switch
                {
                    HttpStatusCode.NotFound => "Nenhum aparelho ativo. Abra o Spotify no celular ou PC e toque algo.",
                    HttpStatusCode.Forbidden => "O Spotify não permitiu essa ação agora.",
                    HttpStatusCode.TooManyRequests => "Muitas ações seguidas. Espere alguns segundos.",
                    _ => $"O Spotify respondeu {(int)response.StatusCode}.",
                });
                return;
            }

            // O Spotify leva um instante para refletir a mudança.
            await Task.Delay(350);
            await RefreshPlaybackAsync(CancellationToken.None);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            Flash("Sem conexão com o Spotify.");
        }
    }

    // ---------- HTTP e tokens ----------

    /// <summary>Chama a Web API com o access token; renova e tenta de novo uma vez se vier 401. Null = sem sessão.</summary>
    private async Task<HttpResponseMessage?> ApiAsync(HttpMethod method, string path, CancellationToken ct)
    {
        var http = _httpFactory.CreateClient(HttpClientName);
        for (var attempt = 0; attempt < 2; attempt++)
        {
            var token = await GetAccessTokenAsync(forceRefresh: attempt > 0, ct);
            if (token is null) return null;

            using var request = new HttpRequestMessage(method, ApiUrl + path);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            if (method != HttpMethod.Get) request.Content = new ByteArrayContent([]); // Content-Length: 0

            var response = await http.SendAsync(request, ct);
            if (response.StatusCode == HttpStatusCode.Unauthorized && attempt == 0)
            {
                response.Dispose();
                continue;
            }

            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                var wait = response.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(30);
                _pausedUntil = DateTimeOffset.Now + wait;
                _logger.LogWarning("Spotify pediu para esperar {Seconds}s (limite de requisições)", wait.TotalSeconds);
            }
            return response;
        }
        return null;
    }

    private async Task<string?> GetAccessTokenAsync(bool forceRefresh, CancellationToken ct)
    {
        await _tokenLock.WaitAsync(ct);
        try
        {
            if (!forceRefresh && _accessToken is not null && DateTimeOffset.Now < _accessExpiresAt - TimeSpan.FromMinutes(1))
                return _accessToken;
            if (_refreshToken is null) return null;

            UseToken(await PostTokenAsync(new Dictionary<string, string>
            {
                ["grant_type"] = "refresh_token",
                ["refresh_token"] = _refreshToken,
                ["client_id"] = _opt.ClientId,
            }, ct));
            return _accessToken;
        }
        catch (SpotifyAuthException ex) when (ex.IsInvalidGrant)
        {
            // Sessão revogada (ex.: removeu o acesso na conta do Spotify).
            _logger.LogWarning("Sessão do Spotify inválida, precisa entrar de novo");
            _refreshToken = null;
            _accessToken = null;
            DeleteSession();
            SetState(new SpotifyState(SpotifyStatus.LoggedOut,
                Message: "A sessão do Spotify expirou. Entre de novo.", MessageUntil: DateTimeOffset.MaxValue));
            return null;
        }
        finally
        {
            _tokenLock.Release();
        }
    }

    private async Task<TokenResponse> PostTokenAsync(Dictionary<string, string> form, CancellationToken ct)
    {
        var http = _httpFactory.CreateClient(HttpClientName);
        using var response = await http.PostAsync(AccountsUrl + "api/token", new FormUrlEncodedContent(form), ct);
        if (!response.IsSuccessStatusCode)
            throw new SpotifyAuthException((int)response.StatusCode, await response.Content.ReadAsStringAsync(ct));

        return await response.Content.ReadFromJsonAsync<TokenResponse>(Json, ct)
               ?? throw new SpotifyAuthException((int)response.StatusCode, "resposta vazia");
    }

    private void UseToken(TokenResponse token)
    {
        _accessToken = token.AccessToken;
        _accessExpiresAt = DateTimeOffset.Now.AddSeconds(token.ExpiresIn);

        // Ao renovar, o Spotify pode mandar um refresh token novo; o antigo deixa de valer, então salva.
        if (!string.IsNullOrEmpty(token.RefreshToken) && token.RefreshToken != _refreshToken)
        {
            var renewed = _refreshToken is not null;
            _refreshToken = token.RefreshToken;
            if (renewed) SaveSession(State.UserName);
        }
    }

    private async Task<string?> FetchDisplayNameAsync()
    {
        try
        {
            using var response = await ApiAsync(HttpMethod.Get, "me", CancellationToken.None);
            if (response is not { IsSuccessStatusCode: true }) return null;
            var me = await response.Content.ReadFromJsonAsync<MeResponse>(Json);
            return me?.DisplayName ?? me?.Id;
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or TaskCanceledException)
        {
            return null;
        }
    }

    // ---------- sessão salva ----------

    private SavedSession? LoadSession()
    {
        try
        {
            if (!File.Exists(_opt.TokenFile)) return null;
            var saved = JsonSerializer.Deserialize<SavedSession>(File.ReadAllText(_opt.TokenFile), Json);
            return string.IsNullOrEmpty(saved?.RefreshToken) ? null : saved;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            _logger.LogWarning("Não consegui ler a sessão do Spotify em {File}: {Message}", _opt.TokenFile, ex.Message);
            return null;
        }
    }

    private void SaveSession(string? displayName)
    {
        if (_refreshToken is null) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_opt.TokenFile)!);
            File.WriteAllText(_opt.TokenFile, JsonSerializer.Serialize(new SavedSession(_refreshToken, displayName), Json));
            if (!OperatingSystem.IsWindows())
                File.SetUnixFileMode(_opt.TokenFile, UnixFileMode.UserRead | UnixFileMode.UserWrite); // só o app lê
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning("Não consegui salvar a sessão do Spotify em {File}: {Message}", _opt.TokenFile, ex.Message);
            Flash("Conectado, mas não consegui salvar a sessão: após reiniciar o container vai pedir login de novo.");
        }
    }

    private void DeleteSession()
    {
        try { File.Delete(_opt.TokenFile); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning("Não consegui apagar {File}: {Message}", _opt.TokenFile, ex.Message);
        }
    }

    // ---------- estado ----------

    private void Flash(string message) =>
        SetState(State with { Message = message, MessageUntil = DateTimeOffset.Now.AddSeconds(8) });

    private void SetState(SpotifyState state)
    {
        State = state;
        Changed?.Invoke();
    }

    private sealed record PendingLogin(string State, string Verifier, DateTimeOffset CreatedAt);
}

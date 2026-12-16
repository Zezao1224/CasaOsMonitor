namespace CasaOSMon.Spotify;

/// <summary>
/// Player de mentira para desenvolver a tela sem conta do Spotify (modo simulado e sem Client ID).
/// Aceita qualquer endereço colado que tenha "code=". As músicas são fictícias.
/// </summary>
public sealed class DemoSpotifyPlayer : ISpotifyPlayer
{
    private static readonly SpotifyTrack[] Playlist =
    [
        new("Luz do Quintal", "Banda Exemplo", "Tardes", null, 214_000, null),
        new("Rodovia Azul", "Trio Imaginário, Convidada", "Estrada", null, 187_000, null),
        new("Café às Seis", "Orquestra de Teste", "Manhãs", null, 242_000, null),
    ];

    private int _index;

    public SpotifyState State { get; private set; } = new(SpotifyStatus.LoggedOut);
    public string RedirectUri => "http://127.0.0.1:8888/callback";
    public event Action? Changed;

    public string BeginLogin()
    {
        const string url = "https://accounts.spotify.com/authorize?client_id=DEMO";
        Set(State with { Status = SpotifyStatus.WaitingForCode, LoginUrl = url });
        return url;
    }

    public void CancelLogin() => Set(new SpotifyState(SpotifyStatus.LoggedOut));

    public Task<bool> CompleteLoginAsync(string pastedUrl)
    {
        if (!pastedUrl.Contains("code=", StringComparison.Ordinal))
        {
            Set(State with { Message = "Esse endereço não tem o código do Spotify (?code=…).", MessageUntil = DateTimeOffset.Now.AddSeconds(8) });
            return Task.FromResult(false);
        }

        Set(new SpotifyState(SpotifyStatus.Connected, "Conta de demonstração", Playing(true, 0)));
        return Task.FromResult(true);
    }

    public Task LogoutAsync()
    {
        Set(new SpotifyState(SpotifyStatus.LoggedOut));
        return Task.CompletedTask;
    }

    public Task TogglePlayAsync()
    {
        if (State.Playback is { } pb)
            Set(State with { Playback = Playing(!pb.IsPlaying, pb.CurrentProgressMs(DateTimeOffset.Now)) });
        return Task.CompletedTask;
    }

    public Task NextAsync() => Skip(+1);
    public Task PreviousAsync() => Skip(-1);

    private Task Skip(int step)
    {
        _index = (_index + step + Playlist.Length) % Playlist.Length;
        Set(State with { Playback = Playing(true, 0) });
        return Task.CompletedTask;
    }

    private SpotifyPlayback Playing(bool playing, int progressMs) =>
        new(playing, Playlist[_index], progressMs, "PC da sala (demo)", DateTimeOffset.Now, new HashSet<string>());

    private void Set(SpotifyState state)
    {
        State = state;
        Changed?.Invoke();
    }
}

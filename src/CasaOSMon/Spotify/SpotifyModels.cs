namespace CasaOSMon.Spotify;

public enum SpotifyStatus
{
    /// <summary>Sem Client ID: o widget mostra como configurar.</summary>
    NotConfigured,
    LoggedOut,
    /// <summary>Link de login gerado; esperando a pessoa colar o endereço de volta.</summary>
    WaitingForCode,
    Connected,
}

public sealed record SpotifyTrack(
    string Title,
    string Artists,
    string? Album,
    string? ImageUrl,
    int DurationMs,
    string? Url);

/// <param name="FetchedAt">Quando o ProgressMs foi lido; a tela avança o tempo localmente a partir daí.</param>
/// <param name="Disallows">Ações que o Spotify não permite agora (ex.: "skipping_prev").</param>
public sealed record SpotifyPlayback(
    bool IsPlaying,
    SpotifyTrack? Track,
    int ProgressMs,
    string? DeviceName,
    DateTimeOffset FetchedAt,
    IReadOnlySet<string> Disallows)
{
    public bool Can(string action) => !Disallows.Contains(action);

    public int CurrentProgressMs(DateTimeOffset now)
    {
        var ms = IsPlaying ? ProgressMs + (now - FetchedAt).TotalMilliseconds : ProgressMs;
        return (int)Math.Clamp(ms, 0, Track?.DurationMs ?? ms);
    }
}

public sealed record SpotifyState(
    SpotifyStatus Status,
    string? UserName = null,
    SpotifyPlayback? Playback = null,
    string? LoginUrl = null,
    string? Message = null,
    DateTimeOffset MessageUntil = default,
    string? Problem = null)
{
    // Problem: erro que continua enquanto não for resolvido (ex.: o Spotify recusa ler o player).
    public string? VisibleMessage(DateTimeOffset now) => now < MessageUntil ? Message : null;
}

public interface ISpotifyPlayer
{
    SpotifyState State { get; }
    string RedirectUri { get; }
    event Action? Changed;

    /// <summary>Gera o link de login (PKCE) e passa para <see cref="SpotifyStatus.WaitingForCode"/>.</summary>
    string BeginLogin();
    void CancelLogin();

    /// <summary>Recebe o endereço colado (…/callback?code=…&amp;state=…) e troca o código pela sessão.</summary>
    Task<bool> CompleteLoginAsync(string pastedUrl);
    Task LogoutAsync();

    Task TogglePlayAsync();
    Task NextAsync();
    Task PreviousAsync();
}

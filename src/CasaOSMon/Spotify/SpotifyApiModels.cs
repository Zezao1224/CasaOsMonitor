namespace CasaOSMon.Spotify;

// Só os campos usados das respostas do Spotify (snake_case, convertido pelo JsonNamingPolicy.SnakeCaseLower).

internal sealed record TokenResponse(string AccessToken, int ExpiresIn, string? RefreshToken);

internal sealed record MeResponse(string? Id, string? DisplayName);

internal sealed record PlayerResponse(
    bool IsPlaying,
    int? ProgressMs,
    PlayerItem? Item,
    PlayerDevice? Device,
    PlayerActions? Actions);

internal sealed record PlayerItem(
    string? Name,
    int DurationMs,
    PlayerArtist[]? Artists,
    PlayerAlbum? Album,
    PlayerShow? Show,       // episódios de podcast
    PlayerImage[]? Images,  // episódios de podcast
    ExternalUrls? ExternalUrls);

internal sealed record PlayerArtist(string Name);
internal sealed record PlayerAlbum(string? Name, PlayerImage[]? Images);
internal sealed record PlayerShow(string? Name, PlayerImage[]? Images);
internal sealed record PlayerImage(string Url, int? Width);
internal sealed record ExternalUrls(string? Spotify);
internal sealed record PlayerDevice(string? Name);
internal sealed record PlayerActions(Dictionary<string, bool>? Disallows);

internal sealed record SavedSession(string RefreshToken, string? DisplayName);

internal sealed class SpotifyAuthException(int status, string body)
    : Exception($"Spotify respondeu {status}: {body}")
{
    public int Status { get; } = status;
    public bool IsInvalidGrant => body.Contains("invalid_grant", StringComparison.Ordinal);
}

namespace ArideevSunoPresence;

public sealed class TrackInfo
{
    public bool HasTrack { get; set; }
    public string Title { get; set; } = "Canción desconocida";
    public string Artist { get; set; } = "Artista desconocido";
    public string Album { get; set; } = "";
    public string Style { get; set; } = "";
    public string ArtistHandle { get; set; } = "";
    public string? CoverUrl { get; set; }
    public string? TrackId { get; set; }
    public string? SourceId { get; set; }
    public string? PageUrl { get; set; }
    public string? AudioId { get; set; }
    public string? TaskId { get; set; }
    public int DurationSeconds { get; set; }
    public double PositionSeconds { get; set; }
    /// <summary>Instante (Unix ms) en que el navegador capturó PositionSeconds.</summary>
    public long CapturedAtUnixMs { get; set; }
    public bool IsPlaying { get; set; }
    public string Source { get; set; } = "browser";
    public string ExtensionVersion { get; set; } = "";

    // Browser diagnostics. These fields are informational and never contain page content
    // beyond the current track's visible metadata.
    public bool MediaSessionAvailable { get; set; }
    public bool MediaSessionHasMetadata { get; set; }
    public string MediaSessionState { get; set; } = "unknown";
    public int AudioElementCount { get; set; }
    public int VideoElementCount { get; set; }
    public int PlayingMediaCount { get; set; }
    public string DiagnosticMessage { get; set; } = "";

    public string Fingerprint => string.Join("|", TrackId ?? "", Title, Artist, Album, Style, CoverUrl ?? "", IsPlaying);

    public TrackInfo Sanitized()
    {
        static string Clean(string? value, int max, string fallback)
        {
            var result = (value ?? "").Replace('\r', ' ').Replace('\n', ' ').Trim();
            return string.IsNullOrWhiteSpace(result) ? fallback : result[..Math.Min(result.Length, max)];
        }

        var cover = SafeHttps(CoverUrl, 2048);
        var page = SafeSunoPage(PageUrl);
        var duration = Math.Clamp(DurationSeconds, 0, 86400);
        var position = double.IsFinite(PositionSeconds) ? Math.Clamp(PositionSeconds, 0, 86400) : 0;
        if (duration > 0) position = Math.Min(position, duration);
        return new TrackInfo
        {
            HasTrack = HasTrack,
            Title = Clean(Title, 120, "Canción desconocida"),
            Artist = Clean(Artist, 100, "Artista desconocido"),
            Album = Clean(Album, 100, ""),
            Style = Clean(Style, 100, ""),
            ArtistHandle = CleanHandle(ArtistHandle),
            CoverUrl = cover,
            TrackId = Clean(TrackId, 300, ""),
            SourceId = Clean(SourceId, 64, "unknown"),
            PageUrl = page ?? "https://suno.com",
            AudioId = CleanIdentifier(AudioId),
            TaskId = CleanIdentifier(TaskId),
            DurationSeconds = duration,
            PositionSeconds = position,
            CapturedAtUnixMs = CapturedAtUnixMs > 0 ? CapturedAtUnixMs : 0,
            IsPlaying = HasTrack && IsPlaying,
            Source = Clean(Source, 20, "Suno"),
            ExtensionVersion = Clean(ExtensionVersion, 24, ""),
            MediaSessionAvailable = MediaSessionAvailable,
            MediaSessionHasMetadata = MediaSessionHasMetadata,
            MediaSessionState = Clean(MediaSessionState, 24, "unknown"),
            AudioElementCount = Math.Clamp(AudioElementCount, 0, 200),
            VideoElementCount = Math.Clamp(VideoElementCount, 0, 200),
            PlayingMediaCount = Math.Clamp(PlayingMediaCount, 0, 200),
            DiagnosticMessage = Clean(DiagnosticMessage, 240, "")
        };
    }

    private static string? SafeHttps(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > maxLength
            || !Uri.TryCreate(value, UriKind.Absolute, out var uri)) return null;
        return uri.Scheme == Uri.UriSchemeHttps && string.IsNullOrEmpty(uri.UserInfo) ? uri.ToString() : null;
    }

    private static string? SafeSunoPage(string? value)
    {
        if (!string.IsNullOrWhiteSpace(value) && value.Length <= 512
            && Uri.TryCreate(value, UriKind.Absolute, out var uri)
            && uri.Scheme == Uri.UriSchemeHttps && string.IsNullOrEmpty(uri.UserInfo)
            && (uri.Host.Equals("suno.com", StringComparison.OrdinalIgnoreCase)
                || uri.Host.EndsWith(".suno.com", StringComparison.OrdinalIgnoreCase)))
            return uri.ToString();
        return null;
    }

    private static string CleanHandle(string? value)
    {
        var result = (value ?? "").Trim().TrimStart('@');
        if (result.Length is < 1 or > 64) return "";
        return result.All(ch => char.IsLetterOrDigit(ch) || ch is '_' or '-' or '.') ? result : "";
    }

    private static string CleanIdentifier(string? value)
    {
        var result = (value ?? "").Trim();
        return SunoApiLyricsService.IsValidIdentifier(result) ? result : "";
    }
}

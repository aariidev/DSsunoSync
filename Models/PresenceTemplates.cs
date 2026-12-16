namespace ArideevSunoPresence;

public sealed record PresenceTemplates
{
    public string PlayingDetails { get; init; } = "{cancion}";
    public string PlayingState { get; init; } = "{artista}";
    public string PausedDetails { get; init; } = "{cancion}";
    public string PausedState { get; init; } = "En pausa · {artista}";

    public PresenceTemplates Sanitized() => new()
    {
        PlayingDetails = Clean(PlayingDetails, "{cancion}"),
        PlayingState = Clean(PlayingState, "{artista}"),
        PausedDetails = Clean(PausedDetails, "{cancion}"),
        PausedState = Clean(PausedState, "En pausa · {artista}")
    };

    private static string Clean(string? value, string fallback)
    {
        var clean = (value ?? "").Replace('\r', ' ').Replace('\n', ' ').Trim();
        return clean.Length == 0 ? fallback : clean[..Math.Min(clean.Length, 120)];
    }
}

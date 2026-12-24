namespace ArideevSunoPresence;

public sealed class SongHistoryItem
{
    public string Title { get; set; } = "";
    public string Artist { get; set; } = "";
    public string? PageUrl { get; set; }
    public string? CoverUrl { get; set; }
    public string Style { get; set; } = "";
    public bool IsFavorite { get; set; }
    public DateTimeOffset PlayedAt { get; set; }
    public string PlayedText => PlayedAt.ToLocalTime().ToString("dd/MM HH:mm");
    public string DayText => PlayedAt.ToLocalTime().ToString("dddd d MMMM", System.Globalization.CultureInfo.GetCultureInfo("es-ES"));
    public string FavoriteLabel => IsFavorite ? "Quitar" : "Fijar";
}

public sealed class ToastHistoryItem
{
    public string Kind { get; set; } = "info";
    public string Title { get; set; } = "";
    public string Body { get; set; } = "";
    public DateTimeOffset At { get; set; }
    public string TimeText => At.ToLocalTime().ToString("dd/MM HH:mm");
}

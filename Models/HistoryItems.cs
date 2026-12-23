namespace ArideevSunoPresence;

public sealed class SongHistoryItem
{
    public string Title { get; set; } = "";
    public string Artist { get; set; } = "";
    public string? PageUrl { get; set; }
    public string? CoverUrl { get; set; }
    public DateTimeOffset PlayedAt { get; set; }
    public string PlayedText => PlayedAt.ToLocalTime().ToString("dd/MM HH:mm");
}

public sealed class ToastHistoryItem
{
    public string Kind { get; set; } = "info";
    public string Title { get; set; } = "";
    public string Body { get; set; } = "";
    public DateTimeOffset At { get; set; }
    public string TimeText => At.ToLocalTime().ToString("dd/MM HH:mm");
}

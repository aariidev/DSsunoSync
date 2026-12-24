namespace ArideevSunoPresence;

public sealed class ListenEvent
{
    public string Title { get; set; } = "";
    public string Artist { get; set; } = "";
    public string? PageUrl { get; set; }
    public string? CoverUrl { get; set; }
    public string Style { get; set; } = "";
    public DateTimeOffset StartedAt { get; set; }
    public int ListenedSeconds { get; set; }
}

public sealed class ListeningStatsSnapshot
{
    public int TodaySeconds { get; init; }
    public int WeekSeconds { get; init; }
    public int PlayCount { get; init; }
    public IReadOnlyList<TopSongStat> TopSongs { get; init; } = [];
    public IReadOnlyList<DayActivityStat> RecentDays { get; init; } = [];
}

public sealed class TopSongStat
{
    public string Title { get; init; } = "";
    public string Artist { get; init; } = "";
    public string? PageUrl { get; init; }
    public string? CoverUrl { get; init; }
    public int Plays { get; init; }
    public int Seconds { get; init; }
    public string Summary => $"{Plays} {(Plays == 1 ? "vez" : "veces")} · {FormatMinutes(Seconds)}";

    private static string FormatMinutes(int seconds)
    {
        var minutes = Math.Max(1, (int)Math.Round(seconds / 60d));
        return minutes == 1 ? "1 min" : $"{minutes} min";
    }
}

public sealed class DayActivityStat
{
    public DateTime Day { get; init; }
    public int Seconds { get; init; }
    public string Label => Day.ToString("dd");
    public double BarHeight => Math.Clamp(8 + Seconds / 18d, 8, 42);
}

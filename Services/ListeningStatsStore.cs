using System.IO;
using System.Text.Json;

namespace ArideevSunoPresence;

public sealed class ListeningStatsStore
{
    private readonly string _path;
    private readonly List<ListenEvent> _events = [];
    private ListenEvent? _open;

    public ListeningStatsStore(string path)
    {
        _path = path;
        Load();
    }

    public void Begin(TrackInfo track)
    {
        CloseOpen(DateTimeOffset.Now);
        if (!track.HasTrack) return;
        _open = new ListenEvent
        {
            Title = track.Title,
            Artist = track.Artist,
            PageUrl = track.PageUrl,
            CoverUrl = track.CoverUrl,
            Style = track.Style,
            StartedAt = DateTimeOffset.Now
        };
    }

    public void Tick(bool playing, double elapsedSeconds)
    {
        if (_open is null || !playing) return;
        _open.ListenedSeconds = Math.Max(_open.ListenedSeconds, (int)Math.Round(Math.Max(0, elapsedSeconds)));
    }

    public void CloseOpen(DateTimeOffset now)
    {
        if (_open is null) return;
        if (_open.ListenedSeconds >= 20)
        {
            _events.Insert(0, _open);
            if (_events.Count > 400) _events.RemoveRange(400, _events.Count - 400);
            Save();
        }
        _open = null;
        _ = now;
    }

    public ListeningStatsSnapshot Snapshot()
    {
        var now = DateTime.Now;
        var today = now.Date;
        var weekStart = today.AddDays(-6);
        var todaySeconds = _events.Where(item => item.StartedAt.LocalDateTime.Date == today).Sum(item => item.ListenedSeconds);
        var weekSeconds = _events.Where(item => item.StartedAt.LocalDateTime.Date >= weekStart).Sum(item => item.ListenedSeconds);
        var top = _events
            .GroupBy(item => $"{item.Title}|{item.Artist}", StringComparer.OrdinalIgnoreCase)
            .Select(group => new TopSongStat
            {
                Title = group.First().Title,
                Artist = group.First().Artist,
                PageUrl = group.First().PageUrl,
                CoverUrl = group.Select(item => item.CoverUrl).FirstOrDefault(url => !string.IsNullOrWhiteSpace(url)),
                Plays = group.Count(),
                Seconds = group.Sum(item => item.ListenedSeconds)
            })
            .OrderByDescending(item => item.Seconds)
            .ThenByDescending(item => item.Plays)
            .Take(5)
            .ToList();

        var days = Enumerable.Range(0, 14)
            .Select(offset => today.AddDays(offset - 13))
            .Select(day => new DayActivityStat
            {
                Day = day,
                Seconds = _events.Where(item => item.StartedAt.LocalDateTime.Date == day).Sum(item => item.ListenedSeconds)
            })
            .ToList();

        return new ListeningStatsSnapshot
        {
            TodaySeconds = todaySeconds + (_open?.ListenedSeconds ?? 0),
            WeekSeconds = weekSeconds + (_open?.ListenedSeconds ?? 0),
            PlayCount = _events.Count,
            TopSongs = top,
            RecentDays = days
        };
    }

    private void Load()
    {
        try
        {
            if (!File.Exists(_path)) return;
            var items = JsonSerializer.Deserialize<List<ListenEvent>>(File.ReadAllText(_path));
            if (items is null) return;
            _events.Clear();
            _events.AddRange(items.Take(400));
        }
        catch
        {
            _events.Clear();
        }
    }

    private void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllText(_path, JsonSerializer.Serialize(_events));
        }
        catch
        {
            // Las estadísticas son locales y opcionales.
        }
    }
}

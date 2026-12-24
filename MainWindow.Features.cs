using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using MediaColor = System.Windows.Media.Color;

namespace ArideevSunoPresence;

public partial class MainWindow
{
    private readonly ListeningStatsStore _listeningStats = new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Arideev", "SunoPresence", "listening-stats.json"));
    private readonly LyricsOffsetStore _lyricsOffsets = new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Arideev", "SunoPresence", "lyrics-offsets.json"));
    private readonly SunoStyleService _styleService = new();
    private FullscreenLyricsWindow? _fullscreenLyrics;
    private FloatingLyricsWindow? _floatingLyrics;
    private GlobalHotkey? _miniPlayerHotkey;
    private TaskbarProgress? _taskbarProgress;
    private string _historyQuery = "";
    private string? _styleLookupId;

    public string MiniPlayerShape => _settings.MiniPlayerShape;
    public double? FloatingLyricsLeft => _settings.FloatingLyricsLeft;
    public double? FloatingLyricsTop => _settings.FloatingLyricsTop;

    private string DataFolder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Arideev", "SunoPresence");

    private void InitializeListeningFeatures()
    {
        SourceInitialized += (_, _) =>
        {
            _miniPlayerHotkey = new GlobalHotkey(this);
            _miniPlayerHotkey.Pressed += () => Dispatcher.BeginInvoke(ToggleMiniPlayer);
            _miniPlayerHotkey.Register();
            _taskbarProgress = new TaskbarProgress(this);
            _taskbarProgress.Attach();
            _taskbarProgress.OpenSunoRequested += () => Dispatcher.BeginInvoke(OpenCurrentTrackFromMenu);
            _taskbarProgress.CopyRequested += () => Dispatcher.BeginInvoke(CopyCurrentTrackFromMenu);
            _taskbarProgress.MiniPlayerRequested += () => Dispatcher.BeginInvoke(ToggleMiniPlayer);
        };
        Closed += (_, _) =>
        {
            _listeningStats.CloseOpen(DateTimeOffset.Now);
            _miniPlayerHotkey?.Dispose();
            _fullscreenLyrics?.Close();
            _floatingLyrics?.Close();
        };
        RefreshEmptyListenState();
        RefreshListeningStatsUi();
        RefreshLyricsOffsetLabel();
    }

    private void MaybeShowOnboarding()
    {
        if (_settings.OnboardingCompleted || _startInBackground) return;
        var dialog = new OnboardingWindow(this) { Owner = this };
        dialog.ShowDialog();
        _settings.OnboardingCompleted = true;
        if (!string.IsNullOrWhiteSpace(dialog.ChosenTheme))
            ApplyThemeChoice(dialog.ChosenTheme);
        try { SaveSettings(); } catch { }
        if (dialog.OpenExtension)
            OpenExtensionPage_Click(this, new RoutedEventArgs());
        if (dialog.OpenDiscord)
            OpenDiscordDeveloper_Click(this, new RoutedEventArgs());
    }

    private PresencePublishOptions CurrentPresenceOptions() => new()
    {
        PrivateMode = _settings.PrivateMode,
        SecondButton = _settings.DiscordSecondButton
    };

    private void AppNav_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string tag }) return;
        if (tag == "HomePlayer")
        {
            if (_menuScreenOpen) CloseMenuScreen();
            return;
        }
        if (Enum.TryParse<DrawerSection>(tag, out var section))
            OpenMenuScreen(section, toggle: false);
    }

    private void RefreshEmptyListenState()
    {
        if (EmptyOpenSunoButton is null) return;
        var idle = _track is not { HasTrack: true };
        EmptyOpenSunoButton.Visibility = idle ? Visibility.Visible : Visibility.Collapsed;
        if (TrackStyle is not null && idle)
        {
            TrackStyle.Text = "";
            TrackStyle.Visibility = Visibility.Collapsed;
        }
    }

    private void ShowTrackStyle(string? style)
    {
        if (TrackStyle is null) return;
        TrackStyle.Text = style ?? "";
        TrackStyle.Visibility = string.IsNullOrWhiteSpace(style) ? Visibility.Collapsed : Visibility.Visible;
    }

    private async Task EnsureTrackStyleAsync(TrackInfo track)
    {
        if (!string.IsNullOrWhiteSpace(track.Style) || string.IsNullOrWhiteSpace(track.AudioId)) return;
        if (string.Equals(_styleLookupId, track.AudioId, StringComparison.Ordinal)) return;
        _styleLookupId = track.AudioId;
        var style = await _styleService.GetStyleAsync(track.AudioId);
        if (string.IsNullOrWhiteSpace(style) || _track is null) return;
        if (!string.Equals(_track.AudioId, track.AudioId, StringComparison.Ordinal)) return;
        _track.Style = style;
        ShowTrackStyle(style);
        await _presence.UpdateTrackAsync(_track, _settings.DiscordApplicationId, _settings.Enabled, _settings.GetPresenceTemplates(), options: CurrentPresenceOptions());
    }

    private void NoteListening(TrackInfo track, bool changed)
    {
        if (changed) _listeningStats.Begin(track);
        _listeningStats.Tick(track.IsPlaying, GetElapsedTrackSeconds());
        RefreshListeningStatsUi();
        RefreshTaskbar();
        RefreshLyricSurfaces();
    }

    private void RefreshTaskbar()
    {
        if (_taskbarProgress is null) return;
        if (_track is not { HasTrack: true } track)
        {
            _taskbarProgress.Update(0, false, false);
            return;
        }
        var progress = track.DurationSeconds > 0
            ? Math.Clamp(GetElapsedTrackSeconds() / track.DurationSeconds * 100, 0, 100)
            : 0;
        _taskbarProgress.Update(progress, true, !track.IsPlaying);
    }

    private void RefreshListeningStatsUi()
    {
        if (StatsSummaryText is null) return;
        var snapshot = _listeningStats.Snapshot();
        StatsSummaryText.Text = snapshot.PlayCount == 0
            ? "Cuando escuches, aquí verás el tiempo de hoy y de la semana."
            : $"Hoy {FormatListenTime(snapshot.TodaySeconds)} · Semana {FormatListenTime(snapshot.WeekSeconds)} · {snapshot.PlayCount} escuchas";
        StatsTopList.ItemsSource = snapshot.TopSongs.Select(song => $"{song.Title} — {song.Artist} · {song.Summary}").ToList();
        StatsDaysList.ItemsSource = snapshot.RecentDays;
    }

    private static string FormatListenTime(int seconds)
    {
        var minutes = Math.Max(0, seconds) / 60;
        return minutes < 60 ? $"{minutes} min" : $"{minutes / 60} h {minutes % 60} min";
    }

    private string CurrentLyricsKey() =>
        _track is { HasTrack: true } track
            ? $"{track.AudioId}|{track.Title}|{track.Artist}"
            : "";

    private double CurrentLyricsOffsetSeconds() => _lyricsOffsets.Get(CurrentLyricsKey()) / 1000d;

    private void RefreshLyricsOffsetLabel()
    {
        if (LyricsOffsetText is null) return;
        LyricsOffsetText.Text = $"Sincronía {_lyricsOffsets.Get(CurrentLyricsKey())} ms";
    }

    private void LyricsEarlier_Click(object sender, RoutedEventArgs e) => NudgeLyrics(250);
    private void LyricsLater_Click(object sender, RoutedEventArgs e) => NudgeLyrics(-250);

    private void NudgeLyrics(int delta)
    {
        _lyricsOffsets.Nudge(CurrentLyricsKey(), delta);
        RefreshLyricsOffsetLabel();
        UpdateLyricsPosition();
    }

    private void TogglePrivateMode()
    {
        PrivateModeCheckBox.IsChecked = PrivateModeCheckBox.IsChecked != true;
        SaveSettingsFromUi();
        RefreshMiniPlayer();
        RefreshLyricSurfaces();
        ShowCopySnackbar(_settings.PrivateMode ? "Modo privado activado" : "Modo privado desactivado");
    }

    private void OpenFullscreenLyrics_Click(object sender, RoutedEventArgs e)
    {
        if (_fullscreenLyrics is { IsVisible: true })
        {
            _fullscreenLyrics.Activate();
            return;
        }
        _fullscreenLyrics = new FullscreenLyricsWindow(this);
        _fullscreenLyrics.Closed += (_, _) => _fullscreenLyrics = null;
        _fullscreenLyrics.Show();
        RefreshLyricSurfaces();
    }

    private void ToggleFloatingLyrics_Click(object sender, RoutedEventArgs e)
    {
        if (_floatingLyrics is { IsVisible: true })
        {
            CloseFloatingLyrics();
            return;
        }
        _floatingLyrics = new FloatingLyricsWindow(this, _settings.FloatingLyricsMode);
        _floatingLyrics.Show();
        _settings.FloatingLyricsOpen = true;
        try { SaveSettings(); } catch { }
        RefreshLyricSurfaces();
    }

    public void CloseFloatingLyrics()
    {
        if (_floatingLyrics is null) return;
        _floatingLyrics.Close();
        _floatingLyrics = null;
        _settings.FloatingLyricsOpen = false;
        try { SaveSettings(); } catch { }
    }

    public void RememberFloatingLyricsPosition(double left, double top)
    {
        _settings.FloatingLyricsLeft = left;
        _settings.FloatingLyricsTop = top;
        try { SaveSettings(); } catch { }
    }

    public void RememberFloatingLyricsMode(string mode)
    {
        _settings.FloatingLyricsMode = mode;
        try { SaveSettings(); } catch { }
    }

    public void RememberMiniPlayerShape(string shape)
    {
        _settings.MiniPlayerShape = shape;
        try { SaveSettings(); } catch { }
    }

    private void RefreshLyricSurfaces()
    {
        var title = _settings.PrivateMode ? "Modo privado" : _track?.Title ?? "Sin canción";
        var artist = _settings.PrivateMode ? "SunoSync" : _track?.Artist ?? "Suno";
        var style = _track?.Style ?? "";
        var cover = CoverImage.Source as BitmapSource;
        var lines = _lyricsViewModel.GetLyricLines();
        _fullscreenLyrics?.Refresh(title, artist, style, cover, lines, _lyricsViewModel.ActiveLineIndex);
        _floatingLyrics?.UpdateLyric(_lyricsViewModel.CurrentLine, _lyricsViewModel.NextLine);
    }

    private void OpenShareCard_Click(object sender, RoutedEventArgs e)
    {
        if (_track is not { HasTrack: true } track)
        {
            ShowCopySnackbar("Pon una canción para crear la tarjeta");
            return;
        }
        var lines = new List<string>();
        if (!string.IsNullOrWhiteSpace(_lyricsViewModel.CurrentLine) && _lyricsViewModel.CurrentLine != "♪")
            lines.Add(_lyricsViewModel.CurrentLine);
        if (!string.IsNullOrWhiteSpace(_lyricsViewModel.NextLine))
            lines.Add(_lyricsViewModel.NextLine);
        var accent = _artworkAccent ?? MediaColor.FromRgb(217, 133, 166);
        var window = new ShareCardWindow(
            this,
            _settings.PrivateMode ? "Canción de Suno" : track.Title,
            _settings.PrivateMode ? "SunoSync" : track.Artist,
            track.Style,
            lines,
            CoverImage.Source as BitmapSource,
            accent);
        window.ShowDialog();
    }

    private void SongHistorySearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        _historyQuery = SongHistorySearchBox.Text.Trim();
        RenderSongHistory();
    }

    private void ToggleSongFavorite_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is not Button { Tag: SongHistoryItem item }) return;
        var stored = _songHistory.FirstOrDefault(song =>
            string.Equals(song.Title, item.Title, StringComparison.Ordinal)
            && string.Equals(song.Artist, item.Artist, StringComparison.Ordinal)
            && string.Equals(song.PageUrl, item.PageUrl, StringComparison.Ordinal));
        if (stored is null) return;
        stored.IsFavorite = !stored.IsFavorite;
        SaveSongHistory();
        RenderSongHistory();
    }

    private void ExportSongHistory_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Filter = "CSV|*.csv",
            FileName = "sunosync-historial.csv"
        };
        if (dialog.ShowDialog(this) != true) return;
        var csv = new StringBuilder();
        csv.AppendLine("titulo,artista,estilo,fecha,enlace,fijada");
        foreach (var song in _songHistory)
        {
            csv.Append(Csv(song.Title)).Append(',')
                .Append(Csv(song.Artist)).Append(',')
                .Append(Csv(song.Style)).Append(',')
                .Append(Csv(song.PlayedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm"))).Append(',')
                .Append(Csv(song.PageUrl ?? "")).Append(',')
                .Append(song.IsFavorite ? "si" : "no")
                .AppendLine();
        }
        File.WriteAllText(dialog.FileName, csv.ToString(), Encoding.UTF8);
        ShowCopySnackbar("Historial exportado");
    }

    private static string Csv(string value) => "\"" + value.Replace("\"", "\"\"") + "\"";


    private IEnumerable<SongHistoryItem> VisibleSongHistory()
    {
        IEnumerable<SongHistoryItem> items = _songHistory;
        if (!string.IsNullOrWhiteSpace(_historyQuery))
        {
            items = items.Where(song =>
                song.Title.Contains(_historyQuery, StringComparison.OrdinalIgnoreCase)
                || song.Artist.Contains(_historyQuery, StringComparison.OrdinalIgnoreCase));
        }
        return items.OrderByDescending(song => song.IsFavorite).ThenByDescending(song => song.PlayedAt);
    }
}

using CommunityToolkit.Mvvm.ComponentModel;

namespace ArideevSunoPresence;

public partial class LyricsViewModel : ObservableObject
{
    private readonly LyricsService _lyricsService = new();
    private IReadOnlyList<LyricLine> _lines = Array.Empty<LyricLine>();
    private CancellationTokenSource? _request;
    private string? _trackKey;
    private int _lineIndex = -2;

    [ObservableProperty]
    private string _previousLine = string.Empty;

    [ObservableProperty]
    private string _currentLine = string.Empty;

    [ObservableProperty]
    private string _nextLine = string.Empty;

    [ObservableProperty]
    private string _status = "Ari, la letra aparecerá aquí";

    public async Task LoadTrackAsync(TrackInfo track)
    {
        ArgumentNullException.ThrowIfNull(track);

        var key = $"{track.Artist.Trim()}|{track.Title.Trim()}|{track.DurationSeconds}".ToLowerInvariant();
        _trackKey = key;
        CancelCurrentRequest();

        var request = new CancellationTokenSource();
        _request = request;
        var token = request.Token;
        _lines = Array.Empty<LyricLine>();
        _lineIndex = -2;
        PreviousLine = string.Empty;
        CurrentLine = string.Empty;
        NextLine = string.Empty;
        Status = "Ari, buscando letra sincronizada…";

        try
        {
            var lines = await _lyricsService.GetSyncedLyricsAsync(
                track.Title, track.Artist, track.DurationSeconds, token);
            if (token.IsCancellationRequested || !string.Equals(key, _trackKey, StringComparison.Ordinal)) return;

            _lines = lines;
            Status = lines.Count > 0
                ? "Ari, letra sincronizada · LRCLIB"
                : "Ari, no encontré letra sincronizada para esta canción";
            UpdatePosition(track.PositionSeconds);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // Una canción nueva sustituyó esta consulta.
        }
        catch (LyricsRateLimitException ex)
        {
            if (string.Equals(key, _trackKey, StringComparison.Ordinal))
            {
                var waitSeconds = Math.Max(1, (int)Math.Ceiling(ex.RetryAfter.TotalSeconds));
                Status = $"Ari, LRCLIB pidió una pausa de {waitSeconds} s. Prueba de nuevo después.";
            }
        }
        catch
        {
            if (string.Equals(key, _trackKey, StringComparison.Ordinal))
                Status = "Ari, no pude cargar la letra. Cambia de canción para volver a intentar.";
        }
        finally
        {
            if (ReferenceEquals(_request, request))
            {
                _request = null;
                request.Dispose();
            }
        }
    }

    public void UpdatePosition(double seconds)
    {
        if (_lines.Count == 0) return;

        var index = LyricsService.FindLineIndex(_lines, seconds);
        if (index == _lineIndex) return;
        _lineIndex = index;
        PreviousLine = index > 0 ? _lines[index - 1].Text : string.Empty;
        CurrentLine = index >= 0 ? _lines[index].Text : "♪";
        NextLine = index + 1 < _lines.Count ? _lines[index + 1].Text : string.Empty;
    }

    public void Reset()
    {
        CancelCurrentRequest();
        _trackKey = null;
        _lines = Array.Empty<LyricLine>();
        _lineIndex = -2;
        PreviousLine = string.Empty;
        CurrentLine = string.Empty;
        NextLine = string.Empty;
        Status = "Ari, la letra aparecerá aquí";
    }

    private void CancelCurrentRequest()
    {
        var request = _request;
        _request = null;
        if (request is null) return;
        request.Cancel();
        request.Dispose();
    }
}

using CommunityToolkit.Mvvm.ComponentModel;
using System.IO;
using System.Net.Http;
using System.Text.Json;

namespace ArideevSunoPresence;

public partial class LyricsViewModel : ObservableObject
{
    private readonly LyricsService _lyricsService = new();
    private readonly SunoApiLyricsService _sunoApiLyricsService = new();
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

    private IReadOnlyList<LyricWord> _currentWords = Array.Empty<LyricWord>();
    private int _activeWordIndex = -1;

    public IReadOnlyList<LyricWord> CurrentWords
    {
        get => _currentWords;
        private set => SetProperty(ref _currentWords, value);
    }

    public int ActiveWordIndex
    {
        get => _activeWordIndex;
        private set => SetProperty(ref _activeWordIndex, value);
    }

    public async Task LoadTrackAsync(TrackInfo track, string? apiKey)
    {
        ArgumentNullException.ThrowIfNull(track);

        var key = $"{track.Artist.Trim()}|{track.Title.Trim()}|{track.DurationSeconds}|{track.TaskId}|{track.AudioId}".ToLowerInvariant();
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
        CurrentWords = Array.Empty<LyricWord>();
        ActiveWordIndex = -1;
        Status = "Ari, buscando letra sincronizada…";

        try
        {
            IReadOnlyList<LyricLine> lines = Array.Empty<LyricLine>();
            string? providerNote = null;
            if (!string.IsNullOrWhiteSpace(apiKey))
            {
                if (SunoApiLyricsService.IsValidIdentifier(track.TaskId)
                    && SunoApiLyricsService.IsValidIdentifier(track.AudioId))
                {
                    try
                    {
                        lines = await _sunoApiLyricsService.GetTimestampedLyricsAsync(
                            apiKey, track.TaskId!, track.AudioId!, token);
                        if (lines.Count == 0) providerNote = "SunoAPI.org no devolvió letra; se probó LRCLIB.";
                    }
                    catch (SunoApiLyricsException ex)
                    {
                        providerNote = $"{ex.Message} Se probó LRCLIB.";
                    }
                    catch (Exception ex) when (IsLyricsRequestFailure(ex) && !token.IsCancellationRequested)
                    {
                        providerNote = $"SunoAPI.org no respondió ({ex.GetType().Name}); se probó LRCLIB.";
                    }
                }
                else
                {
                    providerNote = "Faltan los IDs de SunoAPI.org; se probó LRCLIB.";
                }
            }

            var source = "SunoAPI.org";
            if (lines.Count == 0)
            {
                lines = await _lyricsService.GetSyncedLyricsAsync(
                    track.Title, track.Artist, track.DurationSeconds, token);
                source = "LRCLIB";
            }
            if (token.IsCancellationRequested || !string.Equals(key, _trackKey, StringComparison.Ordinal)) return;

            _lines = lines;
            Status = lines.Count > 0
                ? source == "SunoAPI.org"
                    ? "Ari, sincronizando cada palabra · SunoAPI.org"
                    : $"Ari, letra sincronizada · LRCLIB{(providerNote is null ? "" : " · " + providerNote)}"
                : $"Ari, no encontré letra sincronizada para esta canción{(providerNote is null ? "" : " · " + providerNote)}";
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
        catch (Exception ex) when (IsLyricsRequestFailure(ex))
        {
            if (string.Equals(key, _trackKey, StringComparison.Ordinal))
                Status = $"Ari, no pude cargar la letra ({ex.GetType().Name}). Cambia de canción para volver a intentar.";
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
        if (index != _lineIndex)
        {
            _lineIndex = index;
            PreviousLine = index > 0 ? _lines[index - 1].Text : string.Empty;
            CurrentWords = index >= 0 ? _lines[index].Words ?? Array.Empty<LyricWord>() : Array.Empty<LyricWord>();
            CurrentLine = index >= 0 ? _lines[index].Text : "♪";
            NextLine = index + 1 < _lines.Count ? _lines[index + 1].Text : string.Empty;
        }

        var activeWordIndex = index >= 0 ? FindActiveWordIndex(_lines[index].Words, seconds) : -1;
        if (activeWordIndex != ActiveWordIndex) ActiveWordIndex = activeWordIndex;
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
        CurrentWords = Array.Empty<LyricWord>();
        ActiveWordIndex = -1;
        Status = "Ari, la letra aparecerá aquí";
    }

    private static int FindActiveWordIndex(IReadOnlyList<LyricWord>? words, double seconds)
    {
        if (words is null || words.Count == 0 || !double.IsFinite(seconds)) return -1;
        for (var index = 0; index < words.Count; index++)
        {
            if (seconds >= words[index].StartSeconds && seconds < words[index].EndSeconds)
                return index;
        }
        return -1;
    }

    private static bool IsLyricsRequestFailure(Exception exception) =>
        exception is HttpRequestException or JsonException or InvalidDataException
            or TimeoutException or TaskCanceledException or SunoApiLyricsException;

    private void CancelCurrentRequest()
    {
        var request = _request;
        _request = null;
        if (request is null) return;
        request.Cancel();
        request.Dispose();
    }
}

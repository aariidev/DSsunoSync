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
    private string _status = "La letra aparecerá aquí";

    [ObservableProperty]
    private bool _hasLyrics;

    [ObservableProperty]
    private bool _hasActiveTrack;

    private IReadOnlyList<LyricWord> _currentWords = Array.Empty<LyricWord>();
    private int _activeWordIndex = -1;

    /// <summary>Posición actual de reproducción; evita usar una posición vieja al terminar de cargar la letra.</summary>
    public Func<double>? PositionProvider { get; set; }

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

        var resolvedAudioId = SunoApiLyricsService.IsValidIdentifier(track.AudioId)
            ? track.AudioId!
            : LyricsService.ExtractAudioIdFromUrl(track.PageUrl) ?? "";
        var key = $"{track.Artist.Trim()}|{track.Title.Trim()}|{track.DurationSeconds}|{track.TaskId}|{resolvedAudioId}".ToLowerInvariant();
        _trackKey = key;
        CancelCurrentRequest();

        var request = new CancellationTokenSource();
        _request = request;
        var token = request.Token;
        _lines = Array.Empty<LyricLine>();
        _lineIndex = -2;
        HasActiveTrack = true;
        HasLyrics = false;
        PreviousLine = string.Empty;
        CurrentLine = string.Empty;
        NextLine = string.Empty;
        CurrentWords = Array.Empty<LyricWord>();
        ActiveWordIndex = -1;
        Status = "Buscando letra…";

        try
        {
            IReadOnlyList<LyricLine> lines = Array.Empty<LyricLine>();
            var sourceLabel = "";
            var isEstimated = false;
            string? providerNote = null;

            // 1. SunoAPI.org (palabra a palabra) cuando hay API key + taskId + audioId
            if (!string.IsNullOrWhiteSpace(apiKey))
            {
                if (SunoApiLyricsService.IsValidIdentifier(track.TaskId)
                    && SunoApiLyricsService.IsValidIdentifier(resolvedAudioId))
                {
                    try
                    {
                        lines = await _sunoApiLyricsService.GetTimestampedLyricsAsync(
                            apiKey, track.TaskId!, resolvedAudioId, token);
                        sourceLabel = "SunoAPI.org";
                        if (lines.Count == 0) providerNote = "SunoAPI.org sin letra";
                    }
                    catch (SunoApiLyricsException ex)
                    {
                        providerNote = ex.Message;
                    }
                    catch (Exception ex) when (IsLyricsRequestFailure(ex) && !token.IsCancellationRequested)
                    {
                        providerNote = $"SunoAPI.org no respondió ({ex.GetType().Name})";
                    }
                }
                else
                {
                    providerNote = "Falta Task ID de SunoAPI.org";
                }
            }

            // 2. Letra original de la canción en Suno (si tenemos audioId en la URL o metadata)
            if (lines.Count == 0 && SunoApiLyricsService.IsValidIdentifier(resolvedAudioId))
            {
                var sunoResult = await _lyricsService.GetSunoClipLyricsAsync(
                    resolvedAudioId, track.DurationSeconds, token);
                if (sunoResult.Lines.Count > 0)
                {
                    lines = sunoResult.Lines;
                    sourceLabel = sunoResult.SourceLabel;
                    isEstimated = sunoResult.IsEstimated;
                }
            }

            // 3. LRCLIB (sincronizada o texto plano estimado)
            if (lines.Count == 0)
            {
                var lrcResult = await _lyricsService.GetBestLyricsAsync(
                    track.Title, track.Artist, track.DurationSeconds, token);
                if (lrcResult.Lines.Count > 0)
                {
                    lines = lrcResult.Lines;
                    sourceLabel = lrcResult.SourceLabel;
                    isEstimated = lrcResult.IsEstimated;
                }
            }

            if (token.IsCancellationRequested || !string.Equals(key, _trackKey, StringComparison.Ordinal)) return;

            _lines = lines;
            HasLyrics = lines.Count > 0;
            if (HasLyrics)
            {
                var modeLabel = sourceLabel == "SunoAPI.org"
                    ? "Sincronizada palabra a palabra · SunoAPI.org"
                    : isEstimated
                        ? $"Letra cargada · {sourceLabel} (avance estimado)"
                        : $"Letra sincronizada · {sourceLabel}";
                Status = modeLabel;
                var livePosition = PositionProvider?.Invoke() ?? track.PositionSeconds;
                UpdatePosition(livePosition);
            }
            else
            {
                Status = providerNote is null
                    ? "Sin letra disponible para esta canción."
                    : $"Sin letra disponible · {providerNote}.";
            }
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
                Status = $"LRCLIB pidió una pausa de {waitSeconds} s. Prueba de nuevo después.";
            }
        }
        catch (Exception ex) when (IsLyricsRequestFailure(ex))
        {
            if (string.Equals(key, _trackKey, StringComparison.Ordinal))
                Status = $"No se pudo cargar la letra ({ex.GetType().Name}).";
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
            if (index < 0)
            {
                PreviousLine = string.Empty;
                CurrentWords = Array.Empty<LyricWord>();
                CurrentLine = "♪";
                NextLine = _lines[0].Text;
            }
            else
            {
                PreviousLine = index > 0 ? _lines[index - 1].Text : string.Empty;
                CurrentWords = _lines[index].Words ?? Array.Empty<LyricWord>();
                CurrentLine = _lines[index].Text;
                NextLine = index + 1 < _lines.Count ? _lines[index + 1].Text : string.Empty;
            }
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
        HasActiveTrack = false;
        HasLyrics = false;
        PreviousLine = string.Empty;
        CurrentLine = string.Empty;
        NextLine = string.Empty;
        CurrentWords = Array.Empty<LyricWord>();
        ActiveWordIndex = -1;
        Status = "La letra aparecerá aquí";
    }

    private static int FindActiveWordIndex(IReadOnlyList<LyricWord>? words, double seconds)
    {
        if (words is null || words.Count == 0 || !double.IsFinite(seconds)) return -1;
        var startedWord = -1;
        for (var index = 0; index < words.Count; index++)
        {
            var word = words[index];
            if (seconds < word.StartSeconds) break;
            if (seconds < word.EndSeconds) return index;
            // Mantiene resaltada la última palabra iniciada durante micro-silencios entre palabras.
            startedWord = index;
        }
        return startedWord;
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

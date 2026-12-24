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
    private double _durationSeconds;

    [ObservableProperty]
    private double _lineProgress;

    [ObservableProperty]
    private string _lyricsMeta = string.Empty;

    [ObservableProperty]
    private bool _isEstimated;

    [ObservableProperty]
    private bool _isWordSynced;

    /// <summary>Posición actual de reproducción; evita usar una posición vieja al terminar de cargar la letra.</summary>
    public Func<double>? PositionProvider { get; set; }

    public string GetFullLyricsText() =>
        string.Join(Environment.NewLine, _lines.Select(line => line.Text).Where(text => !string.IsNullOrWhiteSpace(text)));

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
        _durationSeconds = Math.Max(0, track.DurationSeconds);
        HasActiveTrack = true;
        HasLyrics = false;
        PreviousLine = string.Empty;
        CurrentLine = string.Empty;
        NextLine = string.Empty;
        CurrentWords = Array.Empty<LyricWord>();
        ActiveWordIndex = -1;
        LineProgress = 0;
        LyricsMeta = string.Empty;
        IsEstimated = false;
        IsWordSynced = false;
        Status = "Buscando letra sincronizada…";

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

            // 2. Fuentes por líneas: la letra sincronizada siempre gana a un texto plano estimado.
            //    LRCLIB y el clip de Suno se consultan en paralelo para no retrasar la carga.
            if (lines.Count == 0)
            {
                // Lanza LRCLIB y el clip de Suno a la vez. Si LRCLIB ya trae una
                // letra realmente sincronizada se usa sin esperar al clip.
                var lrcTask = _lyricsService.GetBestLyricsAsync(
                    track.Title, track.Artist, track.DurationSeconds, token);
                var sunoTask = SunoApiLyricsService.IsValidIdentifier(resolvedAudioId)
                    ? _lyricsService.GetSunoClipLyricsAsync(resolvedAudioId, track.DurationSeconds, token)
                    : Task.FromResult(LyricsFetchResult.Empty);

                Exception? lrcError = null;
                var lrcResult = LyricsFetchResult.Empty;
                try
                {
                    lrcResult = await lrcTask;
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex) when (IsLyricsRequestFailure(ex) || ex is LyricsRateLimitException)
                {
                    lrcError = ex;
                }

                if (lrcResult.Lines.Count > 0 && !lrcResult.IsEstimated)
                {
                    ObserveLateFailure(sunoTask);
                    lines = lrcResult.Lines;
                    sourceLabel = lrcResult.SourceLabel;
                    isEstimated = false;
                }
                else
                {
                    var sunoResult = LyricsFetchResult.Empty;
                    try
                    {
                        sunoResult = await sunoTask;
                    }
                    catch (OperationCanceledException) when (token.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch
                    {
                        // El fallback de Suno nunca debe impedir usar LRCLIB.
                    }

                    if (sunoResult.Lines.Count > 0 && !sunoResult.IsEstimated)
                    {
                        lines = sunoResult.Lines;
                        sourceLabel = sunoResult.SourceLabel;
                        isEstimated = false;
                    }
                    else if (sunoResult.Lines.Count > 0)
                    {
                        // La letra original del clip suele coincidir mejor con canciones generadas en Suno.
                        lines = sunoResult.Lines;
                        sourceLabel = sunoResult.SourceLabel;
                        isEstimated = true;
                    }
                    else if (lrcResult.Lines.Count > 0)
                    {
                        lines = lrcResult.Lines;
                        sourceLabel = lrcResult.SourceLabel;
                        isEstimated = true;
                    }
                    else if (lrcError is not null)
                    {
                        throw lrcError;
                    }
                }
            }

            if (token.IsCancellationRequested || !string.Equals(key, _trackKey, StringComparison.Ordinal)) return;

            _lines = lines;
            HasLyrics = lines.Count > 0;
            IsEstimated = HasLyrics && isEstimated;
            IsWordSynced = HasLyrics && lines.Any(line => line.Words is { Count: > 0 });
            if (HasLyrics)
            {
                LyricsMeta = IsWordSynced
                    ? $"{sourceLabel} · palabra a palabra"
                    : isEstimated
                        ? $"{sourceLabel} · tiempos estimados"
                        : $"{sourceLabel} · sincronizada";
                var modeLabel = IsWordSynced
                    ? $"Letra sincronizada palabra a palabra · {sourceLabel}"
                    : isEstimated
                        ? $"Letra cargada · {sourceLabel} (avance estimado)"
                        : $"Letra sincronizada · {sourceLabel}";
                Status = modeLabel;
                var livePosition = PositionProvider?.Invoke() ?? track.PositionSeconds;
                UpdatePosition(livePosition);
            }
            else
            {
                LyricsMeta = string.Empty;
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

        var progress = 0.0;
        if (index >= 0 && double.IsFinite(seconds))
        {
            var lineStart = _lines[index].Time;
            var lineEnd = index + 1 < _lines.Count
                ? _lines[index + 1].Time
                : _durationSeconds > lineStart ? _durationSeconds : lineStart + 6.0;
            if (_lines[index].Words is { Count: > 0 } lineWords)
                lineEnd = Math.Max(lineEnd, lineWords[^1].EndSeconds);
            if (lineEnd <= lineStart + 0.05) lineEnd = lineStart + 0.8;
            progress = Math.Clamp((seconds - lineStart) / (lineEnd - lineStart), 0, 1);
        }
        if (Math.Abs(progress - LineProgress) >= 0.002 || (progress == 0 && LineProgress != 0) || (progress == 1 && LineProgress != 1))
            LineProgress = progress;
    }

    public void Reset()
    {
        CancelCurrentRequest();
        _trackKey = null;
        _lines = Array.Empty<LyricLine>();
        _lineIndex = -2;
        _durationSeconds = 0;
        HasActiveTrack = false;
        HasLyrics = false;
        PreviousLine = string.Empty;
        CurrentLine = string.Empty;
        NextLine = string.Empty;
        CurrentWords = Array.Empty<LyricWord>();
        ActiveWordIndex = -1;
        LineProgress = 0;
        LyricsMeta = string.Empty;
        IsEstimated = false;
        IsWordSynced = false;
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

    private static void ObserveLateFailure(Task task)
    {
        if (task.IsCompleted)
        {
            _ = task.Exception;
            return;
        }
        // Si LRCLIB ya resolvió, el clip de Suno puede terminar después; observamos
        // su error para que no quede como excepción no controlada.
        _ = task.ContinueWith(
            static completed => _ = completed.Exception,
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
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

using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ArideevSunoPresence;

public sealed record LyricsFetchResult(
    IReadOnlyList<LyricLine> Lines,
    string SourceLabel,
    bool IsEstimated)
{
    public static readonly LyricsFetchResult Empty = new(Array.Empty<LyricLine>(), "", false);
}

public sealed class LyricsService
{
    private const int MaxResponseBytes = 2 * 1024 * 1024;
    private const int MaxCacheEntries = 256;
    private static readonly TimeSpan MinimumRequestInterval = TimeSpan.FromMilliseconds(700);
    private static readonly HttpClient Client = CreateHttpClient();
    private static readonly SemaphoreSlim RequestGate = new(1, 1);
    private static readonly ConcurrentDictionary<string, LyricsFetchResult> Cache = new(StringComparer.Ordinal);
    private static readonly Regex TimestampPattern = new(
        @"\[(?<minutes>\d{1,3}):(?<seconds>\d{1,2})(?:[.:](?<fraction>\d{1,3}))?\]",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex OffsetPattern = new(
        @"\[offset\s*:\s*(?<value>[+-]?\d{1,6})\s*\]",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
    private static readonly Regex TitleSuffixPattern = new(
        @"\s*(?:[-–—]\s*(?:remix|extended|radio\s+edit)\b.*|\(\s*(?:remix|extended|radio\s+edit|feat\.?|ft\.?)\b.*\)|\[\s*(?:remix|extended|radio\s+edit|feat\.?|ft\.?)\b.*\])$|\s+(?:feat\.?|ft\.?)\s+.+$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
    private static readonly Regex SectionHeaderPattern = new(
        @"^\s*\[[^\]]{1,40}\]\s*$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex NextDataRegex = new(
        @"<script[^>]*id\s*=\s*[""']__NEXT_DATA__[""'][^>]*>(?<json>.*?)</script>",
        RegexOptions.Compiled | RegexOptions.Singleline | RegexOptions.IgnoreCase);
    private static readonly Regex SunoSongUrlIdPattern = new(
        @"/song/([A-Za-z0-9_-]{8,128})",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
    private static DateTimeOffset _nextRequestAllowed = DateTimeOffset.MinValue;
    private static readonly object DiskCacheGate = new();
    private static bool _diskCacheLoaded;
    private static readonly string DiskCachePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Arideev", "SunoPresence", "lyrics-cache.json");

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd(
            $"Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 Chrome/131 Safari/537.36 SunoSync/{SyncVersion.syncV}");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        return client;
    }

    public static string? ExtractAudioIdFromUrl(string? pageUrl)
    {
        if (string.IsNullOrWhiteSpace(pageUrl)) return null;
        var match = SunoSongUrlIdPattern.Match(pageUrl);
        return match.Success && SunoApiLyricsService.IsValidIdentifier(match.Groups[1].Value)
            ? match.Groups[1].Value
            : null;
    }

    public async Task<LyricsFetchResult> GetSunoClipLyricsAsync(
        string audioId,
        int durationSeconds,
        CancellationToken token)
    {
        if (!SunoApiLyricsService.IsValidIdentifier(audioId)) return LyricsFetchResult.Empty;

        var cacheKey = $"suno|{audioId}|{durationSeconds}".ToLowerInvariant();
        EnsureDiskCacheLoaded();
        if (Cache.TryGetValue(cacheKey, out var cached)) return cached;

        // 1. Endpoint público de clip de Suno
        var clipUrl = $"https://studio-api.prod.suno.com/api/clip/{Uri.EscapeDataString(audioId)}";
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, clipUrl);
            request.Headers.Referrer = new Uri($"https://suno.com/song/{Uri.EscapeDataString(audioId)}");
            using var response = await Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            if (response.IsSuccessStatusCode)
            {
                var json = await ReadLimitedAsync(response, token).ConfigureAwait(false);
                var result = ParseSunoClipJson(json, durationSeconds);
                if (result.Lines.Count > 0) return CacheResult(cacheKey, result);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch { /* Intentamos fallback HTML de la página pública de la canción. */ }

        // 2. Fallback: HTML público de la página de la canción (__NEXT_DATA__)
        try
        {
            using var pageRequest = new HttpRequestMessage(HttpMethod.Get, $"https://suno.com/song/{Uri.EscapeDataString(audioId)}");
            pageRequest.Headers.Accept.Clear();
            pageRequest.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/html"));
            using var response = await Client.SendAsync(pageRequest, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            if (response.IsSuccessStatusCode)
            {
                var html = await ReadLimitedAsync(response, token).ConfigureAwait(false);
                var match = NextDataRegex.Match(html);
                if (match.Success)
                {
                    var result = ParseSunoClipJson(match.Groups["json"].Value, durationSeconds);
                    if (result.Lines.Count > 0) return CacheResult(cacheKey, result);
                }
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch { }

        return LyricsFetchResult.Empty;
    }

    public static LyricsFetchResult ParseSunoClipJson(string json, int durationSeconds)
    {
        if (string.IsNullOrWhiteSpace(json)) return LyricsFetchResult.Empty;
        using var document = JsonDocument.Parse(json);
        var (prompt, parsedDuration) = FindClipPrompt(document.RootElement, depth: 0);
        if (string.IsNullOrWhiteSpace(prompt)) return LyricsFetchResult.Empty;

        var synced = Parse(prompt);
        if (synced.Count > 0)
            return new LyricsFetchResult(synced, "Suno", IsEstimated: false);

        var effectiveDuration = durationSeconds > 0 ? durationSeconds : parsedDuration;
        var estimated = ParsePlainLyrics(prompt, effectiveDuration);
        return estimated.Count > 0
            ? new LyricsFetchResult(estimated, "Suno", IsEstimated: true)
            : LyricsFetchResult.Empty;
    }

    private static (string? Prompt, int DurationSeconds) FindClipPrompt(JsonElement element, int depth)
    {
        if (depth > 8) return (null, 0);

        if (element.ValueKind == JsonValueKind.Object)
        {
            if (element.TryGetProperty("metadata", out var metadata) && metadata.ValueKind == JsonValueKind.Object)
            {
                var prompt = metadata.TryGetProperty("prompt", out var promptProp) && promptProp.ValueKind == JsonValueKind.String
                    ? promptProp.GetString()
                    : null;
                var duration = 0;
                if (metadata.TryGetProperty("duration", out var durProp) && durProp.TryGetDouble(out var dur) && double.IsFinite(dur))
                    duration = Math.Clamp((int)Math.Round(dur), 0, 86400);

                if (!string.IsNullOrWhiteSpace(prompt))
                    return (prompt, duration);
            }

            foreach (var property in element.EnumerateObject())
            {
                if (property.Value.ValueKind is JsonValueKind.Object or JsonValueKind.Array)
                {
                    var nested = FindClipPrompt(property.Value, depth + 1);
                    if (!string.IsNullOrWhiteSpace(nested.Prompt))
                        return nested;
                }
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                var nested = FindClipPrompt(item, depth + 1);
                if (!string.IsNullOrWhiteSpace(nested.Prompt))
                    return nested;
            }
        }

        return (null, 0);
    }

    public async Task<LyricsFetchResult> GetBestLyricsAsync(
        string title,
        string artist,
        int durationSeconds,
        CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(artist))
            return LyricsFetchResult.Empty;

        var cacheKey = $"lrclib|{artist.Trim()}|{title.Trim()}|{durationSeconds}".ToLowerInvariant();
        EnsureDiskCacheLoaded();
        if (Cache.TryGetValue(cacheKey, out var cached)) return cached;

        var originalTitle = title.Trim();
        var cleanTitle = CleanTitle(title);
        var candidates = string.Equals(originalTitle, cleanTitle, StringComparison.OrdinalIgnoreCase)
            ? new[] { originalTitle }
            : new[] { originalTitle, cleanTitle };

        LyricsFetchResult? plainFallback = null;
        foreach (var candidate in candidates)
        {
            var exact = await GetExactAsync(candidate, artist.Trim(), durationSeconds, includeDuration: durationSeconds is > 0 and <= 3600, token)
                .ConfigureAwait(false);
            var lines = Parse(GetStringField(exact, "syncedLyrics"));
            if (lines.Count > 0) return CacheResult(cacheKey, new LyricsFetchResult(lines, "LRCLIB", false));
            plainFallback ??= TryBuildPlainResult(GetStringField(exact, "plainLyrics"), durationSeconds, "LRCLIB");

            if (durationSeconds is > 0 and <= 3600)
            {
                exact = await GetExactAsync(candidate, artist.Trim(), durationSeconds, includeDuration: false, token)
                    .ConfigureAwait(false);
                lines = Parse(GetStringField(exact, "syncedLyrics"));
                if (lines.Count > 0) return CacheResult(cacheKey, new LyricsFetchResult(lines, "LRCLIB", false));
                plainFallback ??= TryBuildPlainResult(GetStringField(exact, "plainLyrics"), durationSeconds, "LRCLIB");
            }

            var search = await SearchAsync(candidate, artist.Trim(), token).ConfigureAwait(false);
            var bestSearch = ParseBestSearchResult(search, durationSeconds);
            if (bestSearch.Lines.Count > 0 && !bestSearch.IsEstimated)
                return CacheResult(cacheKey, bestSearch);
            if (bestSearch.Lines.Count > 0)
                plainFallback ??= bestSearch;
        }

        return plainFallback is not null
            ? CacheResult(cacheKey, plainFallback)
            : LyricsFetchResult.Empty;
    }

    public async Task<IReadOnlyList<LyricLine>> GetSyncedLyricsAsync(
        string title,
        string artist,
        int durationSeconds,
        CancellationToken token)
    {
        var result = await GetBestLyricsAsync(title, artist, durationSeconds, token).ConfigureAwait(false);
        return result.Lines;
    }

    public static string CleanTitle(string title)
    {
        if (string.IsNullOrWhiteSpace(title)) return title;
        var cleaned = TitleSuffixPattern.Replace(title.Trim(), string.Empty).Trim();
        return cleaned.Length < 2 ? title : cleaned;
    }

    public static IReadOnlyList<LyricLine> Parse(string? lrc)
    {
        if (string.IsNullOrWhiteSpace(lrc)) return Array.Empty<LyricLine>();

        // Convención LRC: un offset positivo adelanta la letra (aparece antes).
        var offsetSeconds = 0.0;
        var offsetMatch = OffsetPattern.Match(lrc);
        if (offsetMatch.Success
            && int.TryParse(offsetMatch.Groups["value"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var offsetMilliseconds))
        {
            offsetSeconds = offsetMilliseconds / 1000.0;
        }

        var lines = new List<LyricLine>();
        foreach (var rawLine in lrc.Split('\n'))
        {
            var timestamps = TimestampPattern.Matches(rawLine);
            if (timestamps.Count == 0) continue;

            var text = TimestampPattern.Replace(rawLine, string.Empty).Trim('\r', ' ', '\t');
            if (text.Length == 0) text = "♪";

            foreach (Match timestamp in timestamps)
            {
                if (!int.TryParse(timestamp.Groups["minutes"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var minutes)
                    || !int.TryParse(timestamp.Groups["seconds"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds)
                    || seconds > 59)
                    continue;

                var fractionText = timestamp.Groups["fraction"].Value;
                var fraction = fractionText.Length == 0
                    ? 0
                    : int.Parse(fractionText, NumberStyles.None, CultureInfo.InvariantCulture) / Math.Pow(10, fractionText.Length);
                var time = Math.Max(0, minutes * 60 + seconds + fraction - offsetSeconds);
                lines.Add(new LyricLine(time, text));
            }
        }

        return lines.Count == 0
            ? Array.Empty<LyricLine>()
            : Array.AsReadOnly(lines.OrderBy(line => line.Time).ToArray());
    }

    public static IReadOnlyList<LyricLine> ParsePlainLyrics(string? plainLyrics, int durationSeconds)
    {
        if (string.IsNullOrWhiteSpace(plainLyrics)) return Array.Empty<LyricLine>();

        var cleanedLines = plainLyrics
            .Replace("\r", "")
            .Split('\n')
            .Select(line => line.Trim())
            .Where(line => line.Length > 0 && !SectionHeaderPattern.IsMatch(line))
            .Take(250)
            .ToList();

        if (cleanedLines.Count == 0) return Array.Empty<LyricLine>();

        var usableDuration = durationSeconds > 10 ? durationSeconds - 6.0 : cleanedLines.Count * 3.8;
        var startOffset = durationSeconds > 20 ? 4.0 : 0.5;
        var step = Math.Max(1.6, usableDuration / cleanedLines.Count);

        var timed = new List<LyricLine>(cleanedLines.Count);
        for (var index = 0; index < cleanedLines.Count; index++)
            timed.Add(new LyricLine(startOffset + index * step, cleanedLines[index]));

        return Array.AsReadOnly(timed.ToArray());
    }

    public static int FindLineIndex(IReadOnlyList<LyricLine> lines, double seconds)
    {
        if (lines.Count == 0 || double.IsNaN(seconds)) return -1;

        var low = 0;
        var high = lines.Count - 1;
        var result = -1;
        while (low <= high)
        {
            var middle = low + (high - low) / 2;
            if (lines[middle].Time <= seconds)
            {
                result = middle;
                low = middle + 1;
            }
            else
            {
                high = middle - 1;
            }
        }
        return result;
    }

    private static LyricsFetchResult? TryBuildPlainResult(string? plainLyrics, int durationSeconds, string sourceLabel)
    {
        var lines = ParsePlainLyrics(plainLyrics, durationSeconds);
        return lines.Count > 0 ? new LyricsFetchResult(lines, sourceLabel, IsEstimated: true) : null;
    }

    private static LyricsFetchResult CacheResult(string key, LyricsFetchResult result)
    {
        if (result.Lines.Count == 0) return result;
        EnsureDiskCacheLoaded();
        if (Cache.Count >= MaxCacheEntries) Cache.Clear();
        Cache[key] = result;
        SaveDiskCache();
        return result;
    }

    private static void EnsureDiskCacheLoaded()
    {
        lock (DiskCacheGate)
        {
            if (_diskCacheLoaded) return;
            _diskCacheLoaded = true;
            try
            {
                if (!File.Exists(DiskCachePath)) return;
                var stored = JsonSerializer.Deserialize<Dictionary<string, LyricsFetchResult>>(File.ReadAllText(DiskCachePath));
                if (stored is null) return;
                foreach (var entry in stored.Take(MaxCacheEntries))
                {
                    if (entry.Value?.Lines is { Count: > 0 })
                        Cache[entry.Key] = entry.Value;
                }
            }
            catch
            {
                // Una caché dañada no debe impedir buscar letras nuevas.
            }
        }
    }

    private static void SaveDiskCache()
    {
        lock (DiskCacheGate)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(DiskCachePath)!);
                var snapshot = Cache.Take(MaxCacheEntries).ToDictionary(entry => entry.Key, entry => entry.Value, StringComparer.Ordinal);
                var temporaryPath = DiskCachePath + ".tmp";
                File.WriteAllText(temporaryPath, JsonSerializer.Serialize(snapshot));
                File.Move(temporaryPath, DiskCachePath, overwrite: true);
            }
            catch
            {
                // La caché en disco es una mejora; si falla, la búsqueda en memoria sigue funcionando.
            }
        }
    }

    private static async Task<string?> GetExactAsync(
        string title,
        string artist,
        int durationSeconds,
        bool includeDuration,
        CancellationToken token)
    {
        var query = new List<string>
        {
            $"track_name={Uri.EscapeDataString(title)}",
            $"artist_name={Uri.EscapeDataString(artist)}"
        };
        if (includeDuration)
            query.Add($"duration={durationSeconds.ToString(CultureInfo.InvariantCulture)}");

        return await GetTextAsync($"https://lrclib.net/api/get?{string.Join('&', query)}", token).ConfigureAwait(false);
    }

    private static async Task<string?> SearchAsync(string title, string artist, CancellationToken token)
    {
        var url = "https://lrclib.net/api/search?"
            + $"track_name={Uri.EscapeDataString(title)}&artist_name={Uri.EscapeDataString(artist)}";
        return await GetTextAsync(url, token).ConfigureAwait(false);
    }

    private static async Task<string?> GetTextAsync(string url, CancellationToken token)
    {
        await RequestGate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            var delay = _nextRequestAllowed - DateTimeOffset.UtcNow;
            if (delay > TimeSpan.Zero) await Task.Delay(delay, token).ConfigureAwait(false);

            using var response = await Client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            _nextRequestAllowed = DateTimeOffset.UtcNow + MinimumRequestInterval;

            if (response.StatusCode == HttpStatusCode.NotFound) return null;
            if ((int)response.StatusCode == 429)
            {
                var retryAfter = response.Headers.RetryAfter?.Delta
                    ?? (response.Headers.RetryAfter?.Date is { } date ? date - DateTimeOffset.UtcNow : TimeSpan.FromSeconds(2));
                if (retryAfter < TimeSpan.FromSeconds(1)) retryAfter = TimeSpan.FromSeconds(1);
                _nextRequestAllowed = DateTimeOffset.UtcNow + retryAfter;
                throw new LyricsRateLimitException(retryAfter);
            }

            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength is > MaxResponseBytes)
                throw new InvalidDataException("LRCLIB devolvió una respuesta demasiado grande.");
            return await ReadLimitedAsync(response, token).ConfigureAwait(false);
        }
        finally
        {
            RequestGate.Release();
        }
    }

    private static async Task<string> ReadLimitedAsync(HttpResponseMessage response, CancellationToken token)
    {
        await using var input = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        await using var output = new MemoryStream();
        var buffer = new byte[8192];
        while (true)
        {
            var read = await input.ReadAsync(buffer, token).ConfigureAwait(false);
            if (read == 0) break;
            if (output.Length + read > MaxResponseBytes)
                throw new InvalidDataException("La respuesta de letras superó el tamaño máximo permitido.");
            await output.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(false);
        }
        return Encoding.UTF8.GetString(output.GetBuffer(), 0, checked((int)output.Length));
    }

    private static string? GetStringField(string? json, string propertyName)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        using var document = JsonDocument.Parse(json);
        return document.RootElement.ValueKind == JsonValueKind.Object
            && document.RootElement.TryGetProperty(propertyName, out var field)
            && field.ValueKind == JsonValueKind.String
                ? field.GetString()
                : null;
    }

    private static LyricsFetchResult ParseBestSearchResult(string? json, int durationSeconds)
    {
        if (string.IsNullOrWhiteSpace(json)) return LyricsFetchResult.Empty;
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind != JsonValueKind.Array) return LyricsFetchResult.Empty;

        LyricsFetchResult? plainFallback = null;
        foreach (var item in document.RootElement.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object) continue;
            if (durationSeconds > 0
                && (!item.TryGetProperty("duration", out var durationElement)
                    || durationElement.ValueKind != JsonValueKind.Number
                    || !durationElement.TryGetDouble(out var candidateDuration)
                    || Math.Abs(candidateDuration - durationSeconds) > 5))
                continue;

            var raw = item.GetRawText();
            var parsed = Parse(GetStringField(raw, "syncedLyrics"));
            if (parsed.Count > 0) return new LyricsFetchResult(parsed, "LRCLIB", false);
            plainFallback ??= TryBuildPlainResult(GetStringField(raw, "plainLyrics"), durationSeconds, "LRCLIB");
        }
        return plainFallback ?? LyricsFetchResult.Empty;
    }
}

public sealed class LyricsRateLimitException(TimeSpan retryAfter)
    : Exception("LRCLIB ha pedido reducir la frecuencia de solicitudes.")
{
    public TimeSpan RetryAfter { get; } = retryAfter;
}

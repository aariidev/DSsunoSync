using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ArideevSunoPresence;

public sealed class LyricsService
{
    private const int MaxResponseBytes = 1024 * 1024;
    private const int MaxCacheEntries = 256;
    private static readonly TimeSpan MinimumRequestInterval = TimeSpan.FromMilliseconds(700);
    private static readonly HttpClient Client = CreateHttpClient();
    private static readonly SemaphoreSlim RequestGate = new(1, 1);
    private static readonly ConcurrentDictionary<string, IReadOnlyList<LyricLine>> Cache = new(StringComparer.Ordinal);
    private static readonly Regex TimestampPattern = new(
        @"\[(?<minutes>\d{1,2}):(?<seconds>\d{2})(?:[.:](?<fraction>\d{1,3}))?\]",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex TitleSuffixPattern = new(
        @"\s*(?:[-–—]\s*(?:remix|extended|radio\s+edit)\b.*|\(\s*(?:remix|extended|radio\s+edit|feat\.?|ft\.?)\b.*\)|\[\s*(?:remix|extended|radio\s+edit|feat\.?|ft\.?)\b.*\])$|\s+(?:feat\.?|ft\.?)\s+.+$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
    private static DateTimeOffset _nextRequestAllowed = DateTimeOffset.MinValue;

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd(
            "SunoSync/1.1.10 (https://github.com/aariidev/DSsunoSync)");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        return client;
    }

    public async Task<IReadOnlyList<LyricLine>> GetSyncedLyricsAsync(
        string title,
        string artist,
        int durationSeconds,
        CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(artist))
            return Array.Empty<LyricLine>();

        var cacheKey = $"{artist.Trim()}|{title.Trim()}|{durationSeconds}".ToLowerInvariant();
        if (Cache.TryGetValue(cacheKey, out var cached)) return cached;

        var originalTitle = title.Trim();
        var cleanTitle = CleanTitle(title);
        var candidates = string.Equals(originalTitle, cleanTitle, StringComparison.OrdinalIgnoreCase)
            ? new[] { originalTitle }
            : new[] { originalTitle, cleanTitle };

        foreach (var candidate in candidates)
        {
            var exact = await GetExactAsync(candidate, artist.Trim(), durationSeconds, includeDuration: durationSeconds is > 0 and <= 3600, token)
                .ConfigureAwait(false);
            var lines = Parse(GetSyncedLyrics(exact));
            if (lines.Count > 0) return CacheResult(cacheKey, lines);

            if (durationSeconds is > 0 and <= 3600)
            {
                exact = await GetExactAsync(candidate, artist.Trim(), durationSeconds, includeDuration: false, token)
                    .ConfigureAwait(false);
                lines = Parse(GetSyncedLyrics(exact));
                if (lines.Count > 0) return CacheResult(cacheKey, lines);
            }

            var search = await SearchAsync(candidate, artist.Trim(), token).ConfigureAwait(false);
            lines = ParseBestSearchResult(search, durationSeconds);
            if (lines.Count > 0) return CacheResult(cacheKey, lines);
        }

        return CacheResult(cacheKey, Array.Empty<LyricLine>());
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
                lines.Add(new LyricLine(minutes * 60 + seconds + fraction, text));
            }
        }

        return lines.Count == 0
            ? Array.Empty<LyricLine>()
            : Array.AsReadOnly(lines.OrderBy(line => line.Time).ToArray());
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

    private static IReadOnlyList<LyricLine> CacheResult(string key, IReadOnlyList<LyricLine> lines)
    {
        if (Cache.Count >= MaxCacheEntries) Cache.Clear();
        Cache[key] = lines;
        return lines;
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
                throw new InvalidDataException("LRCLIB devolvió una respuesta demasiado grande.");
            await output.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(false);
        }
        return Encoding.UTF8.GetString(output.GetBuffer(), 0, checked((int)output.Length));
    }

    private static string? GetSyncedLyrics(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        using var document = JsonDocument.Parse(json);
        return document.RootElement.ValueKind == JsonValueKind.Object
            && document.RootElement.TryGetProperty("syncedLyrics", out var lyrics)
            && lyrics.ValueKind == JsonValueKind.String
                ? lyrics.GetString()
                : null;
    }

    private static IReadOnlyList<LyricLine> ParseBestSearchResult(string? json, int durationSeconds)
    {
        if (string.IsNullOrWhiteSpace(json)) return Array.Empty<LyricLine>();
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind != JsonValueKind.Array) return Array.Empty<LyricLine>();

        foreach (var item in document.RootElement.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object) continue;
            if (durationSeconds > 0
                && (!item.TryGetProperty("duration", out var durationElement)
                    || durationElement.ValueKind != JsonValueKind.Number
                    || !durationElement.TryGetDouble(out var candidateDuration)
                    || Math.Abs(candidateDuration - durationSeconds) > 3))
                continue;

            var parsed = Parse(GetSyncedLyrics(item.GetRawText()));
            if (parsed.Count > 0) return parsed;
        }
        return Array.Empty<LyricLine>();
    }
}

public sealed class LyricsRateLimitException(TimeSpan retryAfter)
    : Exception("LRCLIB ha pedido reducir la frecuencia de solicitudes.")
{
    public TimeSpan RetryAfter { get; } = retryAfter;
}

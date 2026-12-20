using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace ArideevSunoPresence;

public sealed class SunoApiLyricsService
{
    private const int MaxResponseBytes = 1024 * 1024;
    private const int MaxAlignedWords = 20000;
    private static readonly HttpClient Client = CreateHttpClient();

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd(
            $"SunoSync/{SyncVersion.syncV} (https://github.com/aariidev/DSsunoSync)");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        return client;
    }

    public async Task<IReadOnlyList<LyricLine>> GetTimestampedLyricsAsync(
        string apiKey,
        string taskId,
        string audioId,
        CancellationToken token)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(apiKey);
        if (!IsValidIdentifier(taskId) || !IsValidIdentifier(audioId))
            throw new ArgumentException("SunoAPI.org necesita los identificadores de tarea y audio.");

        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            "https://api.sunoapi.org/api/v1/generate/get-timestamped-lyrics");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        request.Content = new StringContent(
            JsonSerializer.Serialize(new { taskId, audioId }),
            Encoding.UTF8,
            "application/json");

        using var response = await Client.SendAsync(
            request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
            throw new SunoApiLyricsException($"SunoAPI.org respondió con HTTP {(int)response.StatusCode}.");
        if (response.Content.Headers.ContentLength is > MaxResponseBytes)
            throw new InvalidDataException("SunoAPI.org devolvió una respuesta demasiado grande.");

        var json = await ReadLimitedAsync(response, token).ConfigureAwait(false);
        return ParseTimestampedLyrics(json);
    }

    public static IReadOnlyList<LyricLine> ParseTimestampedLyrics(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("SunoAPI.org devolvió un formato de respuesta no válido.");

        if (root.TryGetProperty("code", out var code))
        {
            if (!TryReadCode(code, out var statusCode))
                throw new SunoApiLyricsException("SunoAPI.org devolvió un código de estado no válido.");
            if (statusCode != 200)
                throw new SunoApiLyricsException($"SunoAPI.org devolvió el código {statusCode}.");
        }

        if (!root.TryGetProperty("data", out var data)
            || data.ValueKind != JsonValueKind.Object
            || !data.TryGetProperty("alignedWords", out var alignedWords)
            || alignedWords.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException("SunoAPI.org no devolvió letras sincronizadas.");

        var words = new List<LyricWord>();
        foreach (var item in alignedWords.EnumerateArray())
        {
            if (words.Count >= MaxAlignedWords) break;
            if (item.ValueKind != JsonValueKind.Object
                || !item.TryGetProperty("word", out var textElement)
                || textElement.ValueKind != JsonValueKind.String
                || !item.TryGetProperty("startS", out var startElement)
                || !startElement.TryGetDouble(out var start)
                || !item.TryGetProperty("endS", out var endElement)
                || !endElement.TryGetDouble(out var end)
                || !double.IsFinite(start) || !double.IsFinite(end)
                || start < 0 || end <= start || end > 86400)
                continue;
            if (item.TryGetProperty("success", out var success)
                && success.ValueKind == JsonValueKind.False)
                continue;

            var text = textElement.GetString();
            if (string.IsNullOrWhiteSpace(text)) continue;
            words.Add(new LyricWord(start, end, text.Trim()));
        }

        return GroupWordsIntoLines(words);
    }

    public static bool IsValidIdentifier(string? value) =>
        !string.IsNullOrWhiteSpace(value)
        && value.Length is >= 6 and <= 128
        && value.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_');

    private static bool TryReadCode(JsonElement code, out int value)
    {
        if (code.ValueKind == JsonValueKind.Number && code.TryGetInt32(out value)) return true;
        if (code.ValueKind == JsonValueKind.String
            && int.TryParse(code.GetString(), NumberStyles.None, CultureInfo.InvariantCulture, out value))
            return true;
        value = 0;
        return false;
    }

    private static IReadOnlyList<LyricLine> GroupWordsIntoLines(IReadOnlyList<LyricWord> source)
    {
        if (source.Count == 0) return Array.Empty<LyricLine>();

        var orderedWords = source.OrderBy(word => word.StartSeconds).ThenBy(word => word.EndSeconds);
        var lines = new List<LyricLine>();
        var currentWords = new List<LyricWord>();
        foreach (var sourceWord in orderedWords)
        {
            var segments = sourceWord.Text.Split('\n');
            for (var segmentIndex = 0; segmentIndex < segments.Length; segmentIndex++)
            {
                if (segmentIndex > 0) FlushLine();
                foreach (var text in segments[segmentIndex].Split(
                    (char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    if (text.Length > 120) continue;
                    if (currentWords.Count >= 9) FlushLine();
                    currentWords.Add(sourceWord with { Text = text });
                    if (EndsLine(text)) FlushLine();
                }
            }
        }
        FlushLine();
        return Array.AsReadOnly(lines.ToArray());

        void FlushLine()
        {
            if (currentWords.Count == 0) return;
            lines.Add(new LyricLine(
                currentWords[0].StartSeconds,
                string.Join(" ", currentWords.Select(word => word.Text)),
                Array.AsReadOnly(currentWords.ToArray())));
            currentWords.Clear();
        }
    }

    private static bool EndsLine(string word) =>
        word.EndsWith('.') || word.EndsWith('!') || word.EndsWith('?') || word.EndsWith(';');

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
                throw new InvalidDataException("SunoAPI.org devolvió una respuesta demasiado grande.");
            await output.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(false);
        }
        return Encoding.UTF8.GetString(output.GetBuffer(), 0, checked((int)output.Length));
    }
}

public sealed class SunoApiLyricsException(string message) : Exception(message)
{
}

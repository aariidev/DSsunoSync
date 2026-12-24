using System.Text.Json;

namespace ArideevSunoPresence;

/// <summary>Convierte la respuesta de letras alineadas de Suno en líneas con tiempos reales.</summary>
public static class SunoAlignedLyrics
{
    private const int MaxLines = 400;
    private const int MaxWords = 4000;

    public static LyricsFetchResult Parse(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return LyricsFetchResult.Empty;
        using var document = JsonDocument.Parse(json);
        return Parse(document.RootElement);
    }

    public static LyricsFetchResult Parse(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object) return LyricsFetchResult.Empty;
        if (root.TryGetProperty("payload", out var payload) && payload.ValueKind == JsonValueKind.Object)
            root = payload;
        else if (root.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Object)
            root = data;

        var lines = ParseLines(root);
        if (lines.Count == 0)
            lines = GroupWords(ParseWords(root, "aligned_words", "alignedWords"));

        return lines.Count == 0
            ? LyricsFetchResult.Empty
            : new LyricsFetchResult(lines, "Suno", IsEstimated: false);
    }

    private static IReadOnlyList<LyricLine> ParseLines(JsonElement root)
    {
        if (!TryGetArray(root, out var array, "aligned_lyrics", "alignedLyrics"))
            return Array.Empty<LyricLine>();

        var lines = new List<LyricLine>();
        foreach (var item in array.EnumerateArray())
        {
            if (lines.Count >= MaxLines) break;
            if (item.ValueKind != JsonValueKind.Object) continue;
            if (!TryReadSeconds(item, out var start, "start_s", "startS")) continue;

            var words = ParseWords(item, "words");
            var text = ReadText(item, "text", "word");
            if (string.IsNullOrWhiteSpace(text) && words.Count > 0)
                text = string.Join(" ", words.Select(word => word.Text));
            text = CleanLyricText(text);
            if (text.Length == 0 || IsSectionHeader(text)) continue;

            lines.Add(new LyricLine(start, text, words.Count > 0 ? words : null));
        }

        return lines.Count == 0 ? Array.Empty<LyricLine>() : lines;
    }

    private static IReadOnlyList<LyricWord> ParseWords(JsonElement root, params string[] names)
    {
        if (!TryGetArray(root, out var array, names)) return Array.Empty<LyricWord>();

        var words = new List<LyricWord>();
        foreach (var item in array.EnumerateArray())
        {
            if (words.Count >= MaxWords) break;
            if (item.ValueKind != JsonValueKind.Object) continue;
            if (item.TryGetProperty("success", out var success) && success.ValueKind == JsonValueKind.False)
                continue;
            if (!TryReadSeconds(item, out var start, "start_s", "startS")) continue;
            if (!TryReadSeconds(item, out var end, "end_s", "endS") || end <= start)
                end = start + 0.12;

            var text = CleanLyricText(ReadText(item, "word", "text"));
            if (text.Length == 0 || text.Length > 80) continue;
            words.Add(new LyricWord(start, end, text));
        }

        return words;
    }

    private static IReadOnlyList<LyricLine> GroupWords(IReadOnlyList<LyricWord> words)
    {
        if (words.Count == 0) return Array.Empty<LyricLine>();

        var lines = new List<LyricLine>();
        var current = new List<LyricWord>();
        foreach (var word in words.OrderBy(item => item.StartSeconds).ThenBy(item => item.EndSeconds))
        {
            if (current.Count >= 8) Flush();
            current.Add(word);
            if (EndsLine(word.Text)) Flush();
            if (lines.Count >= MaxLines) break;
        }
        Flush();
        return lines;

        void Flush()
        {
            if (current.Count == 0) return;
            var text = CleanLyricText(string.Join(" ", current.Select(item => item.Text)));
            if (text.Length > 0 && !IsSectionHeader(text))
                lines.Add(new LyricLine(current[0].StartSeconds, text, current.ToArray()));
            current.Clear();
        }
    }

    private static bool TryGetArray(JsonElement root, out JsonElement array, params string[] names)
    {
        foreach (var name in names)
        {
            if (root.TryGetProperty(name, out array) && array.ValueKind == JsonValueKind.Array)
                return true;
        }
        array = default;
        return false;
    }

    private static bool TryReadSeconds(JsonElement item, out double seconds, params string[] names)
    {
        foreach (var name in names)
        {
            if (item.TryGetProperty(name, out var value) && value.TryGetDouble(out seconds)
                && double.IsFinite(seconds) && seconds >= 0 && seconds <= 86400)
                return true;
        }
        seconds = 0;
        return false;
    }

    private static string ReadText(JsonElement item, params string[] names)
    {
        foreach (var name in names)
        {
            if (item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String)
                return value.GetString() ?? "";
        }
        return "";
    }

    private static string CleanLyricText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        var cleaned = string.Join(" ", text.Replace('\r', ' ').Replace('\n', ' ')
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        return cleaned.Length <= 240 ? cleaned : cleaned[..240];
    }

    private static bool IsSectionHeader(string text) =>
        text.Length is >= 3 and <= 42 && text[0] == '[' && text[^1] == ']';

    private static bool EndsLine(string word) =>
        word.EndsWith('.') || word.EndsWith('!') || word.EndsWith('?') || word.EndsWith(';');
}

using System.Net.Http;
using System.Text.Json;

namespace ArideevSunoPresence;

public sealed class SunoStyleService
{
    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromSeconds(8) };

    public async Task<string> GetStyleAsync(string? audioId, CancellationToken token = default)
    {
        if (!SunoApiLyricsService.IsValidIdentifier(audioId)) return "";
        try
        {
            using var request = new HttpRequestMessage(
                HttpMethod.Get,
                $"https://studio-api.prod.suno.com/api/clip/{Uri.EscapeDataString(audioId!)}");
            request.Headers.Referrer = new Uri($"https://suno.com/song/{Uri.EscapeDataString(audioId!)}");
            using var response = await Client.SendAsync(request, token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) return "";
            var json = await response.Content.ReadAsStringAsync(token).ConfigureAwait(false);
            return ReadStyle(json);
        }
        catch
        {
            return "";
        }
    }

    public static string ReadStyle(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            return FindStyle(document.RootElement, 0);
        }
        catch
        {
            return "";
        }
    }

    private static string FindStyle(JsonElement element, int depth)
    {
        if (depth > 6) return "";
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var name in new[] { "display_tags", "tags", "gpt_description_prompt" })
            {
                if (!element.TryGetProperty(name, out var value)) continue;
                var text = ReadText(value);
                if (!string.IsNullOrWhiteSpace(text)) return Trim(text);
            }

            if (element.TryGetProperty("metadata", out var metadata))
            {
                var nested = FindStyle(metadata, depth + 1);
                if (!string.IsNullOrWhiteSpace(nested)) return nested;
            }

            foreach (var property in element.EnumerateObject())
            {
                if (property.Value.ValueKind is JsonValueKind.Object or JsonValueKind.Array)
                {
                    var nested = FindStyle(property.Value, depth + 1);
                    if (!string.IsNullOrWhiteSpace(nested)) return nested;
                }
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                var nested = FindStyle(item, depth + 1);
                if (!string.IsNullOrWhiteSpace(nested)) return nested;
            }
        }

        return "";
    }

    private static string ReadText(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString() ?? "",
        JsonValueKind.Array => string.Join(", ", value.EnumerateArray()
            .Select(item => item.ValueKind == JsonValueKind.String ? item.GetString() : null)
            .Where(text => !string.IsNullOrWhiteSpace(text))),
        _ => ""
    };

    private static string Trim(string text)
    {
        var clean = text.Replace('\r', ' ').Replace('\n', ' ').Trim();
        return clean.Length <= 100 ? clean : clean[..100];
    }
}

using System.Collections.Concurrent;

namespace ArideevSunoPresence;

/// <summary>Letras alineadas recibidas desde la sesión de Suno en el navegador.</summary>
public static class AlignedLyricsCache
{
    private static readonly ConcurrentDictionary<string, LyricsFetchResult> Items = new(StringComparer.OrdinalIgnoreCase);

    public static event Action<string>? Updated;

    public static void Set(string audioId, LyricsFetchResult result)
    {
        if (string.IsNullOrWhiteSpace(audioId) || result.Lines.Count == 0) return;
        if (Items.Count >= 32) Items.Clear();
        Items[audioId] = result;
        Updated?.Invoke(audioId);
    }

    public static bool TryGet(string? audioId, out LyricsFetchResult result)
    {
        if (!string.IsNullOrWhiteSpace(audioId) && Items.TryGetValue(audioId, out result!))
            return result.Lines.Count > 0;
        result = LyricsFetchResult.Empty;
        return false;
    }
}

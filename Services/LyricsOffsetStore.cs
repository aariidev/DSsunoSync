using System.IO;
using System.Text.Json;

namespace ArideevSunoPresence;

public sealed class LyricsOffsetStore
{
    private readonly string _path;
    private readonly Dictionary<string, int> _offsets = new(StringComparer.OrdinalIgnoreCase);

    public LyricsOffsetStore(string path)
    {
        _path = path;
        Load();
    }

    public int Get(string key) =>
        !string.IsNullOrWhiteSpace(key) && _offsets.TryGetValue(key, out var value) ? value : 0;

    public int Nudge(string key, int deltaMs)
    {
        if (string.IsNullOrWhiteSpace(key)) return 0;
        var next = Math.Clamp(Get(key) + deltaMs, -6000, 6000);
        if (next == 0) _offsets.Remove(key);
        else _offsets[key] = next;
        Save();
        return next;
    }

    private void Load()
    {
        try
        {
            if (!File.Exists(_path)) return;
            var items = JsonSerializer.Deserialize<Dictionary<string, int>>(File.ReadAllText(_path));
            if (items is null) return;
            _offsets.Clear();
            foreach (var pair in items)
                _offsets[pair.Key] = Math.Clamp(pair.Value, -6000, 6000);
        }
        catch
        {
            _offsets.Clear();
        }
    }

    private void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllText(_path, JsonSerializer.Serialize(_offsets));
        }
        catch
        {
        }
    }
}

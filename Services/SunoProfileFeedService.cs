using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ArideevSunoPresence;

public sealed record SunoProfileTrack(
    string Id,
    string Title,
    string Handle,
    string DisplayName,
    string? ImageUrl,
    string? Tags,
    int DurationSeconds,
    int PlayCount,
    int UpvoteCount,
    DateTimeOffset? CreatedAt,
    Uri SongUri);

public sealed record SunoFeedCheckResult(
    IReadOnlyList<SunoProfileTrack> Tracks,
    IReadOnlyList<SunoProfileTrack> NewTracks,
    int UnreadCount,
    bool IsInitialSync,
    string SourceLabel);

public sealed class SunoNotificationItem
{
    public string Id { get; init; } = "";
    public string Title { get; init; } = "";
    public string ArtistLine { get; init; } = "@aarideev";
    public string? ImageUrl { get; init; }
    public string Tags { get; init; } = "";
    public string MetaLine { get; init; } = "";
    public string DateText { get; init; } = "";
    public string SongUrl { get; init; } = "https://suno.com/@aarideev";
    public bool IsUnread { get; init; }
    public bool HasImage => !string.IsNullOrWhiteSpace(ImageUrl);
    public bool HasTags => !string.IsNullOrWhiteSpace(Tags);
}

public sealed class SunoNotificationState
{
    public bool Initialized { get; set; }
    public DateTimeOffset? LastCheckedAt { get; set; }
    public List<string> SeenTrackIds { get; set; } = new();
    public List<string> UnreadTrackIds { get; set; } = new();
    public List<SunoStoredTrack> CachedTracks { get; set; } = new();
}

public sealed class SunoStoredTrack
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string Handle { get; set; } = "aarideev";
    public string DisplayName { get; set; } = "aarideev";
    public string? ImageUrl { get; set; }
    public string? Tags { get; set; }
    public int DurationSeconds { get; set; }
    public int PlayCount { get; set; }
    public int UpvoteCount { get; set; }
    public DateTimeOffset? CreatedAt { get; set; }
    public string SongUrl { get; set; } = "https://suno.com/@aarideev";
}

public sealed class SunoProfileFeedException : Exception
{
    public SunoProfileFeedException(string message, Exception? inner = null) : base(message, inner) { }
}

public sealed class SunoProfileFeedService
{
    public const string DefaultHandle = "aarideev";
    public const string DefaultProfileUrl = "https://suno.com/@aarideev";
    private const int MaxResponseBytes = 2 * 1024 * 1024;
    private const int MaxStoredIds = 400;
    private const int MaxCachedTracks = 20;

    private static readonly Uri ProfileApiUri = new(
        $"https://studio-api.prod.suno.com/api/profiles/{DefaultHandle}?page=1&playlists_sort_by=created_at&clips_sort_by=created_at");
    private static readonly Uri ProfilePageUri = new(DefaultProfileUrl);
    private static readonly Regex NextDataRegex = new(
        @"<script[^>]*id\s*=\s*[""']__NEXT_DATA__[""'][^>]*>(?<json>.*?)</script>",
        RegexOptions.Compiled | RegexOptions.Singleline | RegexOptions.IgnoreCase);
    private static readonly HttpClient Http = CreateHttpClient();

    private readonly string _statePath;

    public SunoProfileFeedService(string settingsDirectory)
    {
        _statePath = Path.Combine(settingsDirectory, "suno-notifications.json");
    }

    public SunoNotificationState LoadState()
    {
        try
        {
            if (!File.Exists(_statePath)) return new SunoNotificationState();
            var json = File.ReadAllText(_statePath);
            var state = JsonSerializer.Deserialize<SunoNotificationState>(json);
            if (state is null) return new SunoNotificationState();
            state.SeenTrackIds ??= new();
            state.UnreadTrackIds ??= new();
            state.CachedTracks ??= new();
            return state;
        }
        catch
        {
            return new SunoNotificationState();
        }
    }

    public void SaveState(SunoNotificationState state)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_statePath)!);
        var json = JsonSerializer.Serialize(state, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(_statePath, json);
    }

    public async Task<SunoFeedCheckResult> CheckForNewTracksAsync(CancellationToken cancellationToken = default)
    {
        var (tracks, sourceLabel) = await FetchTracksAsync(cancellationToken).ConfigureAwait(false);
        var state = LoadState();
        var isInitial = !state.Initialized;
        var seenSet = new HashSet<string>(state.SeenTrackIds, StringComparer.OrdinalIgnoreCase);
        var unreadSet = new HashSet<string>(state.UnreadTrackIds, StringComparer.OrdinalIgnoreCase);
        var newTracks = new List<SunoProfileTrack>();

        foreach (var track in tracks)
        {
            if (!isInitial && seenSet.Add(track.Id))
            {
                newTracks.Add(track);
                unreadSet.Add(track.Id);
            }
            else
            {
                seenSet.Add(track.Id);
            }
        }

        state.Initialized = true;
        state.LastCheckedAt = DateTimeOffset.UtcNow;
        state.SeenTrackIds = seenSet.Take(MaxStoredIds).ToList();
        state.UnreadTrackIds = unreadSet.Take(MaxCachedTracks * 2).ToList();
        state.CachedTracks = tracks.Take(MaxCachedTracks).Select(ToStoredTrack).ToList();
        SaveState(state);

        return new SunoFeedCheckResult(
            tracks,
            newTracks,
            state.UnreadTrackIds.Count,
            isInitial,
            sourceLabel);
    }

    public void MarkAllAsRead()
    {
        var state = LoadState();
        state.UnreadTrackIds.Clear();
        SaveState(state);
    }

    public void MarkAsRead(string trackId)
    {
        if (string.IsNullOrWhiteSpace(trackId)) return;
        var state = LoadState();
        state.UnreadTrackIds.RemoveAll(id => string.Equals(id, trackId, StringComparison.OrdinalIgnoreCase));
        SaveState(state);
    }

    public static IReadOnlyList<SunoNotificationItem> BuildItems(SunoNotificationState state)
    {
        var unread = new HashSet<string>(state.UnreadTrackIds, StringComparer.OrdinalIgnoreCase);
        return state.CachedTracks
            .OrderByDescending(track => track.CreatedAt ?? DateTimeOffset.MinValue)
            .Select(track => ToItem(FromStoredTrack(track), unread.Contains(track.Id)))
            .ToList();
    }

    public static SunoNotificationItem ToItem(SunoProfileTrack track, bool isUnread)
    {
        var metaParts = new List<string>();
        if (track.DurationSeconds > 0)
            metaParts.Add(TimeSpan.FromSeconds(track.DurationSeconds).ToString(@"m\:ss"));
        if (track.PlayCount > 0)
            metaParts.Add($"{FormatCount(track.PlayCount)} repr.");
        if (track.UpvoteCount > 0)
            metaParts.Add($"♥ {FormatCount(track.UpvoteCount)}");

        var dateText = track.CreatedAt is { } created
            ? FormatRelativeDate(created)
            : "Publicada en Suno";

        return new SunoNotificationItem
        {
            Id = track.Id,
            Title = track.Title,
            ArtistLine = string.IsNullOrWhiteSpace(track.DisplayName)
                ? $"@{track.Handle}"
                : $"{track.DisplayName}  ·  @{track.Handle}",
            ImageUrl = track.ImageUrl,
            Tags = TrimTags(track.Tags),
            MetaLine = metaParts.Count > 0 ? string.Join("  ·  ", metaParts) : "Suno",
            DateText = dateText,
            SongUrl = track.SongUri.AbsoluteUri,
            IsUnread = isUnread
        };
    }

    private async Task<(IReadOnlyList<SunoProfileTrack> Tracks, string SourceLabel)> FetchTracksAsync(CancellationToken cancellationToken)
    {
        Exception? apiError = null;
        try
        {
            using var apiRequest = new HttpRequestMessage(HttpMethod.Get, ProfileApiUri);
            apiRequest.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            using var response = await Http.SendAsync(apiRequest, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            if (response.IsSuccessStatusCode)
            {
                var body = await ReadBoundedStringAsync(response, cancellationToken).ConfigureAwait(false);
                var parsed = ParseProfileJson(body);
                if (parsed.Count > 0)
                    return (parsed, "API pública de Suno");
            }
            else if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.ServiceUnavailable)
            {
                apiError = new SunoProfileFeedException($"Suno respondió HTTP {(int)response.StatusCode} al consultar el perfil.");
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            apiError = ex;
        }

        try
        {
            using var pageRequest = new HttpRequestMessage(HttpMethod.Get, ProfilePageUri);
            pageRequest.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/html"));
            using var response = await Http.SendAsync(pageRequest, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.ServiceUnavailable or HttpStatusCode.TooManyRequests)
                throw new SunoProfileFeedException("Suno limitó o bloqueó temporalmente la lectura automática del perfil. Puedes abrir @aarideev directamente en el navegador.");
            response.EnsureSuccessStatusCode();
            var html = await ReadBoundedStringAsync(response, cancellationToken).ConfigureAwait(false);
            var match = NextDataRegex.Match(html);
            if (match.Success)
            {
                var parsed = ParseProfileJson(match.Groups["json"].Value);
                if (parsed.Count > 0)
                    return (parsed, "Perfil web de Suno");
            }
            throw new SunoProfileFeedException("No se encontraron canciones públicas legibles en @aarideev. Comprueba que el perfil tenga canciones públicas.");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (SunoProfileFeedException)
        {
            throw;
        }
        catch (Exception ex)
        {
            var reason = apiError is SunoProfileFeedException ? apiError.Message : ex.Message;
            throw new SunoProfileFeedException($"No se pudo conectar con @aarideev: {reason}", ex);
        }
    }

    public static IReadOnlyList<SunoProfileTrack> ParseProfileJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return Array.Empty<SunoProfileTrack>();
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var profileDisplayName = ReadNestedString(root, "display_name");
        var profileHandle = ReadNestedString(root, "handle");
        var found = new List<SunoProfileTrack>();
        var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        CollectClips(root, profileDisplayName, profileHandle, found, seenIds, depth: 0);

        return found
            .OrderByDescending(track => track.CreatedAt ?? DateTimeOffset.MinValue)
            .Take(MaxCachedTracks)
            .ToList();
    }

    private static void CollectClips(
        JsonElement element,
        string fallbackDisplayName,
        string fallbackHandle,
        List<SunoProfileTrack> output,
        HashSet<string> seenIds,
        int depth)
    {
        if (depth > 8 || output.Count >= MaxCachedTracks * 2) return;

        if (element.ValueKind == JsonValueKind.Object)
        {
            var localDisplayName = ReadString(element, "display_name");
            var localHandle = ReadString(element, "handle");
            if (!string.IsNullOrWhiteSpace(localDisplayName)) fallbackDisplayName = localDisplayName;
            if (!string.IsNullOrWhiteSpace(localHandle)) fallbackHandle = localHandle;

            if (element.TryGetProperty("clips", out var clips) && clips.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in clips.EnumerateArray())
                {
                    var track = TryParseClip(item, fallbackDisplayName, fallbackHandle);
                    if (track is not null && seenIds.Add(track.Id))
                        output.Add(track);
                }
            }

            foreach (var property in element.EnumerateObject())
            {
                if (property.NameEquals("clips")) continue;
                if (property.Value.ValueKind is JsonValueKind.Object or JsonValueKind.Array)
                    CollectClips(property.Value, fallbackDisplayName, fallbackHandle, output, seenIds, depth + 1);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
                CollectClips(item, fallbackDisplayName, fallbackHandle, output, seenIds, depth + 1);
        }
    }

    private static SunoProfileTrack? TryParseClip(JsonElement item, string fallbackDisplayName, string fallbackHandle)
    {
        if (item.ValueKind != JsonValueKind.Object) return null;
        if (item.TryGetProperty("is_public", out var isPublicProp) && isPublicProp.ValueKind == JsonValueKind.False)
            return null;

        var id = ReadString(item, "id");
        if (string.IsNullOrWhiteSpace(id) || id.Length > 80 || !id.All(ch => char.IsLetterOrDigit(ch) || ch == '-' || ch == '_'))
            return null;

        var title = ReadString(item, "title");
        if (string.IsNullOrWhiteSpace(title)) title = "Canción sin título";
        title = title.Replace('\r', ' ').Replace('\n', ' ').Trim();
        if (title.Length > 120) title = title[..120];

        var handle = FirstNonEmpty(ReadString(item, "handle"), fallbackHandle, DefaultHandle);
        var displayName = FirstNonEmpty(ReadString(item, "display_name"), fallbackDisplayName, handle);

        var imageUrl = SafeHttpsImage(FirstNonEmpty(
            ReadString(item, "image_large_url"),
            ReadString(item, "image_url")));

        var tags = "";
        var durationSeconds = 0;
        if (item.TryGetProperty("metadata", out var metadata) && metadata.ValueKind == JsonValueKind.Object)
        {
            tags = ReadString(metadata, "tags");
            if (metadata.TryGetProperty("duration", out var durationProp) && durationProp.TryGetDouble(out var dur) && double.IsFinite(dur))
                durationSeconds = Math.Clamp((int)Math.Round(dur), 0, 86400);
        }

        var playCount = ReadInt32(item, "play_count");
        var upvoteCount = ReadInt32(item, "upvote_count");
        DateTimeOffset? createdAt = DateTimeOffset.TryParse(ReadString(item, "created_at"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsedDate)
            ? parsedDate
            : null;

        var songUri = new Uri($"https://suno.com/song/{Uri.EscapeDataString(id)}");
        return new SunoProfileTrack(id, title, handle, displayName, imageUrl, tags, durationSeconds, playCount, upvoteCount, createdAt, songUri);
    }

    private static SunoStoredTrack ToStoredTrack(SunoProfileTrack track) => new()
    {
        Id = track.Id,
        Title = track.Title,
        Handle = track.Handle,
        DisplayName = track.DisplayName,
        ImageUrl = track.ImageUrl,
        Tags = track.Tags,
        DurationSeconds = track.DurationSeconds,
        PlayCount = track.PlayCount,
        UpvoteCount = track.UpvoteCount,
        CreatedAt = track.CreatedAt,
        SongUrl = track.SongUri.AbsoluteUri
    };

    private static SunoProfileTrack FromStoredTrack(SunoStoredTrack stored)
    {
        var uri = Uri.TryCreate(stored.SongUrl, UriKind.Absolute, out var parsed)
            && parsed.Scheme == Uri.UriSchemeHttps
            && (parsed.Host.Equals("suno.com", StringComparison.OrdinalIgnoreCase)
                || parsed.Host.EndsWith(".suno.com", StringComparison.OrdinalIgnoreCase))
            ? parsed
            : new Uri(DefaultProfileUrl);
        return new SunoProfileTrack(
            stored.Id,
            string.IsNullOrWhiteSpace(stored.Title) ? "Canción en Suno" : stored.Title,
            string.IsNullOrWhiteSpace(stored.Handle) ? DefaultHandle : stored.Handle,
            string.IsNullOrWhiteSpace(stored.DisplayName) ? DefaultHandle : stored.DisplayName,
            SafeHttpsImage(stored.ImageUrl),
            stored.Tags,
            Math.Clamp(stored.DurationSeconds, 0, 86400),
            Math.Max(0, stored.PlayCount),
            Math.Max(0, stored.UpvoteCount),
            stored.CreatedAt,
            uri);
    }

    private static string TrimTags(string? tags)
    {
        var clean = (tags ?? "").Replace('\r', ' ').Replace('\n', ' ').Trim();
        return clean.Length > 72 ? clean[..69] + "…" : clean;
    }

    private static string FormatCount(int count) =>
        count >= 1000 ? $"{count / 1000.0:0.#}k" : count.ToString(CultureInfo.InvariantCulture);

    private static string FormatRelativeDate(DateTimeOffset date)
    {
        var local = date.ToLocalTime();
        var elapsed = DateTimeOffset.Now - local;
        if (elapsed.TotalMinutes < 2) return "Hace un momento";
        if (elapsed.TotalHours < 1) return $"Hace {(int)elapsed.TotalMinutes} min";
        if (elapsed.TotalDays < 1) return $"Hace {(int)elapsed.TotalHours} h";
        if (elapsed.TotalDays < 7) return $"Hace {(int)elapsed.TotalDays} d";
        return local.ToString("dd MMM yyyy", CultureInfo.GetCultureInfo("es-ES"));
    }

    private static string? SafeHttpsImage(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw) || raw.Length > 1024 || !Uri.TryCreate(raw, UriKind.Absolute, out var uri))
            return null;
        return uri.Scheme == Uri.UriSchemeHttps && string.IsNullOrEmpty(uri.UserInfo) ? uri.AbsoluteUri : null;
    }

    private static string ReadNestedString(JsonElement root, string propertyName)
    {
        if (root.ValueKind != JsonValueKind.Object) return "";
        var direct = ReadString(root, propertyName);
        if (!string.IsNullOrWhiteSpace(direct)) return direct;
        if (root.TryGetProperty("props", out var props)
            && props.TryGetProperty("pageProps", out var pageProps))
            return ReadString(pageProps, propertyName);
        return "";
    }

    private static string ReadString(JsonElement element, string propertyName) =>
        element.ValueKind == JsonValueKind.Object
        && element.TryGetProperty(propertyName, out var value)
        && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? ""
            : "";

    private static int ReadInt32(JsonElement element, string propertyName) =>
        element.ValueKind == JsonValueKind.Object
        && element.TryGetProperty(propertyName, out var value)
        && value.TryGetInt32(out var number)
            ? Math.Max(0, number)
            : 0;

    private static string FirstNonEmpty(params string?[] values)
    {
        foreach (var value in values)
            if (!string.IsNullOrWhiteSpace(value)) return value.Trim();
        return "";
    }

    private static async Task<string> ReadBoundedStringAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var buffer = new MemoryStream();
        var chunk = new byte[16 * 1024];
        while (true)
        {
            var read = await stream.ReadAsync(chunk, cancellationToken).ConfigureAwait(false);
            if (read == 0) break;
            if (buffer.Length + read > MaxResponseBytes)
                throw new SunoProfileFeedException("La respuesta de Suno superó el tamaño máximo permitido.");
            buffer.Write(chunk, 0, read);
        }
        return System.Text.Encoding.UTF8.GetString(buffer.ToArray());
    }

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd(
            $"Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 Chrome/131 Safari/537.36 SunoSync/{SyncVersion.syncV}");
        client.DefaultRequestHeaders.Referrer = ProfilePageUri;
        return client;
    }
}

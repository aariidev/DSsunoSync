using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace ArideevSunoPresence;

public enum UpdateCheckStatus
{
    NoRelease,
    UpToDate,
    Downloaded
}

public sealed record UpdateCheckResult(UpdateCheckStatus Status, Version? Version, string? InstallerPath, string? ReleaseNotes = null);
public sealed record UpdateDownloadProgress(long DownloadedBytes, long? TotalBytes, Version? AvailableVersion = null);
public sealed record GitHubReleaseNotes(string Tag, string Name, string Body, DateTimeOffset? PublishedAt, Uri PageUri);

public sealed class GitHubUpdateService
{
    private const long MaxInstallerBytes = 300L * 1024 * 1024;
    private const string InstallerFileName = "ArideevSunoPresence-Update.exe";
    private const string PendingMetadataFileName = "pending-update.json";
    private static readonly Uri LatestReleaseUri = new("https://api.github.com/repos/aariidev/DSsunoSync/releases/latest");
    private static readonly Uri LatestReleasePageUri = new("https://github.com/aariidev/DSsunoSync/releases/latest");
    private static readonly Uri ReleasesAtomUri = new("https://github.com/aariidev/DSsunoSync/releases.atom");
    private static readonly HttpClient Http = CreateHttpClient();
    private static readonly string ReleaseNotesCachePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Arideev", "SunoPresence", "release-notes-cache.json");

    public async Task<IReadOnlyList<GitHubReleaseNotes>> GetRecentReleaseNotesAsync(
        int count = 12, CancellationToken cancellationToken = default)
    {
        count = Math.Clamp(count, 1, 25);
        try
        {
            var apiReleases = await GetRecentReleaseNotesFromApiAsync(count, cancellationToken);
            SaveReleaseNotesCache(apiReleases);
            return apiReleases;
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidDataException or IOException)
        {
            try
            {
                var atomReleases = await GetRecentReleaseNotesFromAtomAsync(count, cancellationToken);
                if (atomReleases.Count > 0)
                {
                    SaveReleaseNotesCache(atomReleases);
                    return atomReleases;
                }
            }
            catch (Exception atomEx) when (atomEx is HttpRequestException or InvalidDataException or IOException or System.Xml.XmlException)
            {
                // Si el feed público también falla, se usa la caché local.
            }

            var cached = TryReadReleaseNotesCache(count);
            if (cached.Count > 0) return cached;
            throw;
        }
    }

    private static async Task<IReadOnlyList<GitHubReleaseNotes>> GetRecentReleaseNotesFromApiAsync(
        int count, CancellationToken cancellationToken)
    {
        var uri = new Uri($"https://api.github.com/repos/aariidev/DSsunoSync/releases?per_page={count}");
        using var response = await Http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (await IsRateLimitResponseAsync(response, cancellationToken))
            throw new HttpRequestException("GitHub limitó las consultas de la API.");
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        if (document.RootElement.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException("GitHub devolvió una lista de publicaciones no válida.");

        var releases = new List<GitHubReleaseNotes>();
        foreach (var item in document.RootElement.EnumerateArray())
        {
            var tag = ReadString(item, "tag_name");
            if (string.IsNullOrWhiteSpace(tag)) continue;
            var rawUrl = ReadString(item, "html_url");
            if (!Uri.TryCreate(rawUrl, UriKind.Absolute, out var pageUri)
                || pageUri.Scheme != Uri.UriSchemeHttps
                || !string.Equals(pageUri.Host, "github.com", StringComparison.OrdinalIgnoreCase))
                continue;

            var name = ReadString(item, "name");
            var body = ReadString(item, "body");
            if (body.Length > 12000) body = body[..12000] + "\n…";
            DateTimeOffset? publishedAt = null;
            var dateText = ReadString(item, "published_at");
            if (DateTimeOffset.TryParse(dateText, out var parsedDate)) publishedAt = parsedDate;
            releases.Add(new GitHubReleaseNotes(tag, string.IsNullOrWhiteSpace(name) ? tag : name, body, publishedAt, pageUri));
        }
        return releases;
    }

    private static async Task<IReadOnlyList<GitHubReleaseNotes>> GetRecentReleaseNotesFromAtomAsync(
        int count, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, ReleasesAtomUri);
        request.Headers.Accept.Clear();
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/atom+xml"));
        using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        var document = await XDocument.LoadAsync(stream, LoadOptions.None, cancellationToken);
        XNamespace atom = "http://www.w3.org/2005/Atom";
        var releases = new List<GitHubReleaseNotes>();
        foreach (var entry in document.Root?.Elements(atom + "entry") ?? [])
        {
            var pageUrl = entry.Elements(atom + "link")
                .Select(link => link.Attribute("href")?.Value)
                .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));
            if (!Uri.TryCreate(pageUrl, UriKind.Absolute, out var pageUri)
                || pageUri.Scheme != Uri.UriSchemeHttps
                || !string.Equals(pageUri.Host, "github.com", StringComparison.OrdinalIgnoreCase))
                continue;

            var tag = pageUri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries).LastOrDefault() ?? "";
            if (string.IsNullOrWhiteSpace(tag)) continue;
            var name = entry.Element(atom + "title")?.Value?.Trim() ?? tag;
            var body = HtmlReleaseNotesToText(entry.Element(atom + "content")?.Value ?? "");
            if (body.Length > 12000) body = body[..12000] + "\n…";
            DateTimeOffset? publishedAt = null;
            if (DateTimeOffset.TryParse(entry.Element(atom + "updated")?.Value, out var parsedDate))
                publishedAt = parsedDate;
            releases.Add(new GitHubReleaseNotes(tag, string.IsNullOrWhiteSpace(name) ? tag : name, body, publishedAt, pageUri));
            if (releases.Count >= count) break;
        }

        if (releases.Count == 0)
            throw new InvalidDataException("El feed público de Releases no devolvió notas.");
        return releases;
    }

    private static string HtmlReleaseNotesToText(string html)
    {
        if (string.IsNullOrWhiteSpace(html)) return "";
        var text = WebUtility.HtmlDecode(html).Replace("\r", "");
        text = Regex.Replace(text, @"<h3[^>]*>", "\n### ", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, @"<h2[^>]*>", "\n## ", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, @"<h1[^>]*>", "\n# ", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, @"<li[^>]*>", "\n- ", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, @"<br\s*/?>", "\n", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, @"</(p|h1|h2|h3|li|ul|ol|div)>", "\n", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, @"<[^>]+>", "");
        text = WebUtility.HtmlDecode(text);
        return Regex.Replace(text, @"\n{3,}", "\n\n").Trim();
    }

    private static void SaveReleaseNotesCache(IReadOnlyList<GitHubReleaseNotes> releases)
    {
        try
        {
            var directory = Path.GetDirectoryName(ReleaseNotesCachePath)!;
            Directory.CreateDirectory(directory);
            var payload = releases.Select(release => new CachedReleaseNotes(
                release.Tag,
                release.Name,
                release.Body,
                release.PublishedAt,
                release.PageUri.AbsoluteUri)).ToList();
            File.WriteAllText(ReleaseNotesCachePath, JsonSerializer.Serialize(payload));
        }
        catch
        {
            // La caché es opcional; las notas siguen disponibles en red.
        }
    }

    private static IReadOnlyList<GitHubReleaseNotes> TryReadReleaseNotesCache(int count)
    {
        try
        {
            if (!File.Exists(ReleaseNotesCachePath)) return [];
            var payload = JsonSerializer.Deserialize<List<CachedReleaseNotes>>(File.ReadAllText(ReleaseNotesCachePath));
            if (payload is null) return [];
            return payload
                .Where(item => Uri.TryCreate(item.PageUrl, UriKind.Absolute, out _))
                .Take(count)
                .Select(item => new GitHubReleaseNotes(
                    item.Tag,
                    item.Name,
                    item.Body,
                    item.PublishedAt,
                    new Uri(item.PageUrl)))
                .ToList();
        }
        catch
        {
            return [];
        }
    }

    private sealed record CachedReleaseNotes(
        string Tag,
        string Name,
        string Body,
        DateTimeOffset? PublishedAt,
        string PageUrl);

    private static string ReadString(JsonElement element, string propertyName)
    {
        return element.TryGetProperty(propertyName, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? ""
            : "";
    }

    public async Task<UpdateCheckResult> CheckAndDownloadAsync(
        Version currentVersion,
        CancellationToken cancellationToken = default,
        IProgress<UpdateDownloadProgress>? progress = null)
    {
        using var releaseResponse = await Http.GetAsync(LatestReleaseUri, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (releaseResponse.StatusCode == HttpStatusCode.NotFound)
            return new UpdateCheckResult(UpdateCheckStatus.NoRelease, null, null);
        if (await IsRateLimitResponseAsync(releaseResponse, cancellationToken))
            return await CheckAndDownloadFromReleasePageAsync(currentVersion, cancellationToken, progress);
        releaseResponse.EnsureSuccessStatusCode();

        await using var releaseStream = await releaseResponse.Content.ReadAsStreamAsync(cancellationToken);
        using var release = await JsonDocument.ParseAsync(releaseStream, cancellationToken: cancellationToken);
        var root = release.RootElement;
        var tag = root.GetProperty("tag_name").GetString()
            ?? throw new InvalidDataException("La versión publicada no contiene una etiqueta.");
        var latestVersion = ParseReleaseVersion(tag);
        if (IsUpToDate(currentVersion, latestVersion))
            return new UpdateCheckResult(UpdateCheckStatus.UpToDate, latestVersion, null);
        progress?.Report(new UpdateDownloadProgress(0, null, latestVersion));
        var releaseNotes = root.TryGetProperty("body", out var bodyElement) && bodyElement.ValueKind == JsonValueKind.String
            ? bodyElement.GetString()
            : null;

        var installerName = $"ArideevSunoPresence-Setup-x64-{latestVersion}.exe";
        var installerAsset = FindAsset(root, installerName)
            ?? throw new InvalidDataException($"La versión {latestVersion} no contiene {installerName}.");
        if (installerAsset.TryGetProperty("size", out var installerSize)
            && installerSize.TryGetInt64(out var installerBytes)
            && installerBytes > MaxInstallerBytes)
            throw new InvalidDataException("El instalador supera el tamaño máximo permitido.");
        var installerUri = GetDownloadUri(installerAsset);
        var expectedHash = GetAssetDigest(installerAsset);
        Uri? checksumUri = null;
        if (expectedHash is null)
        {
            var checksumAsset = FindAsset(root, installerName + ".sha256")
                ?? throw new InvalidDataException("La publicación no incluye el SHA-256 del instalador.");
            if (checksumAsset.TryGetProperty("size", out var checksumSize)
                && checksumSize.TryGetInt64(out var checksumBytes)
                && checksumBytes > 1024)
                throw new InvalidDataException("El archivo SHA-256 publicado es demasiado grande.");
            checksumUri = GetDownloadUri(checksumAsset);
        }
        return await DownloadAndVerifyAsync(latestVersion, installerUri, expectedHash, checksumUri, cancellationToken, progress, releaseNotes);
    }

    private static async Task<UpdateCheckResult> CheckAndDownloadFromReleasePageAsync(
        Version currentVersion, CancellationToken cancellationToken, IProgress<UpdateDownloadProgress>? progress)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, LatestReleasePageUri);
        request.Headers.Accept.Clear();
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/html"));
        using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound)
            return new UpdateCheckResult(UpdateCheckStatus.NoRelease, null, null);
        response.EnsureSuccessStatusCode();

        var finalUri = response.RequestMessage?.RequestUri
            ?? throw new InvalidDataException("GitHub no indicó la URL de la última publicación.");
        if (finalUri.Scheme != Uri.UriSchemeHttps
            || !string.Equals(finalUri.Host, "github.com", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("GitHub redirigió a una URL de publicación no válida.");
        var tag = GetReleaseTagFromUri(finalUri)
            ?? throw new InvalidDataException("No se pudo leer la etiqueta desde la página de Releases de GitHub.");
        var latestVersion = ParseReleaseVersion(tag);
        if (IsUpToDate(currentVersion, latestVersion))
            return new UpdateCheckResult(UpdateCheckStatus.UpToDate, latestVersion, null);
        progress?.Report(new UpdateDownloadProgress(0, null, latestVersion));

        var installerName = $"ArideevSunoPresence-Setup-x64-{latestVersion}.exe";
        return await DownloadAndVerifyAsync(
            latestVersion,
            GetReleaseAssetUri(tag, installerName),
            expectedHash: null,
            GetReleaseAssetUri(tag, installerName + ".sha256"),
            cancellationToken,
            progress,
            releaseNotes: null);
    }

    private static bool IsUpToDate(Version currentVersion, Version latestVersion)
    {
        var normalizedCurrent = new Version(currentVersion.Major, currentVersion.Minor, Math.Max(0, currentVersion.Build));
        var normalizedLatest = new Version(latestVersion.Major, latestVersion.Minor, latestVersion.Build);
        return normalizedLatest <= normalizedCurrent;
    }

    private static Version ParseReleaseVersion(string tag)
    {
        var versionText = tag.StartsWith('v') ? tag[1..] : tag;
        if (!Version.TryParse(versionText, out var version) || version.Build < 0)
            throw new InvalidDataException($"La etiqueta de versión de GitHub no es válida: {tag}");
        return new Version(version.Major, version.Minor, version.Build);
    }

    private static async Task<UpdateCheckResult> DownloadAndVerifyAsync(
        Version version, Uri installerUri, string? expectedHash, Uri? checksumUri,
        CancellationToken cancellationToken, IProgress<UpdateDownloadProgress>? progress, string? releaseNotes)
    {
        if (expectedHash is null)
        {
            if (checksumUri is null)
                throw new InvalidDataException("La publicación no incluye el SHA-256 del instalador.");
            expectedHash = await DownloadChecksumAsync(checksumUri, cancellationToken);
        }
        if (expectedHash.Length != 64 || !expectedHash.All(Uri.IsHexDigit))
            throw new InvalidDataException("El SHA-256 del instalador no es válido.");

        var updateDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Arideev", "SunoPresence", "Updates");
        Directory.CreateDirectory(updateDirectory);
        var installerPath = Path.Combine(updateDirectory, InstallerFileName);
        progress?.Report(new UpdateDownloadProgress(0, null, version));
        if (await IsVerifiedCachedInstallerAsync(updateDirectory, installerPath, version, expectedHash, cancellationToken))
            return new UpdateCheckResult(UpdateCheckStatus.Downloaded, version, installerPath, releaseNotes);

        var temporaryPath = installerPath + ".download";
        try
        {
            await DownloadInstallerAsync(installerUri, temporaryPath, cancellationToken, progress);
            string actualHash;
            await using (var file = File.OpenRead(temporaryPath))
                actualHash = Convert.ToHexString(await SHA256.HashDataAsync(file, cancellationToken));
            if (!string.Equals(actualHash, expectedHash, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("La verificación SHA-256 del instalador ha fallado.");
            File.Move(temporaryPath, installerPath, overwrite: true);
            try
            {
                await File.WriteAllTextAsync(
                    Path.Combine(updateDirectory, PendingMetadataFileName),
                    JsonSerializer.Serialize(new PendingUpdateMetadata(version.ToString(), actualHash)),
                    cancellationToken);
            }
            catch
            {
                // El instalador ya está verificado; no se pierde la actualización si falla la caché de metadatos.
            }
        }
        finally
        {
            if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
        }

        return new UpdateCheckResult(UpdateCheckStatus.Downloaded, version, installerPath, releaseNotes);
    }

    private sealed record PendingUpdateMetadata(string Version, string Sha256);

    private static async Task<bool> IsVerifiedCachedInstallerAsync(
        string updateDirectory, string installerPath, Version version, string expectedHash, CancellationToken cancellationToken)
    {
        try
        {
            if (!File.Exists(installerPath)) return false;
            var metadataPath = Path.Combine(updateDirectory, PendingMetadataFileName);
            if (!File.Exists(metadataPath)) return false;
            var metadata = JsonSerializer.Deserialize<PendingUpdateMetadata>(await File.ReadAllTextAsync(metadataPath, cancellationToken));
            if (metadata is null
                || !string.Equals(metadata.Version, version.ToString(), StringComparison.OrdinalIgnoreCase)
                || !string.Equals(metadata.Sha256, expectedHash, StringComparison.OrdinalIgnoreCase))
                return false;
            var fileInfo = new FileInfo(installerPath);
            if (fileInfo.Length <= 0 || fileInfo.Length > MaxInstallerBytes) return false;
            await using var file = File.OpenRead(installerPath);
            var actualHash = Convert.ToHexString(await SHA256.HashDataAsync(file, cancellationToken));
            return string.Equals(actualHash, expectedHash, StringComparison.OrdinalIgnoreCase);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            return false;
        }
    }

    private static async Task<string> DownloadChecksumAsync(Uri checksumUri, CancellationToken cancellationToken)
    {
        using var response = await Http.GetAsync(checksumUri, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength is > 1024)
            throw new InvalidDataException("El archivo SHA-256 publicado es demasiado grande.");

        var checksumText = await response.Content.ReadAsStringAsync(cancellationToken);
        if (checksumText.Length > 1024)
            throw new InvalidDataException("El archivo SHA-256 publicado es demasiado grande.");
        return checksumText.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()
            ?? throw new InvalidDataException("El archivo SHA-256 publicado está vacío.");
    }

    private static async Task<bool> IsRateLimitResponseAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.StatusCode is not (HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests))
            return false;
        if (response.Headers.TryGetValues("X-RateLimit-Remaining", out var remaining)
            && remaining.FirstOrDefault() == "0")
            return true;

        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        return body.Contains("rate limit", StringComparison.OrdinalIgnoreCase);
    }

    private static string? GetReleaseTagFromUri(Uri uri)
    {
        const string releaseTagPath = "/aariidev/DSsunoSync/releases/tag/";
        var path = uri.AbsolutePath;
        var marker = path.LastIndexOf(releaseTagPath, StringComparison.OrdinalIgnoreCase);
        if (marker < 0) return null;
        var tag = Uri.UnescapeDataString(path[(marker + releaseTagPath.Length)..].Trim('/'));
        return string.IsNullOrWhiteSpace(tag) ? null : tag;
    }

    private static Uri GetReleaseAssetUri(string tag, string assetName)
    {
        return new Uri(
            $"https://github.com/aariidev/DSsunoSync/releases/download/{Uri.EscapeDataString(tag)}/{Uri.EscapeDataString(assetName)}");
    }

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"SunoSync/{SyncVersion.syncV} (https://github.com/aariidev/DSsunoSync)");
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return client;
    }

    private static JsonElement? FindAsset(JsonElement release, string name)
    {
        if (!release.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array)
            return null;
        foreach (var asset in assets.EnumerateArray())
            if (asset.TryGetProperty("name", out var assetName)
                && string.Equals(assetName.GetString(), name, StringComparison.Ordinal))
                return asset;
        return null;
    }

    private static Uri GetDownloadUri(JsonElement asset)
    {
        var urlText = asset.GetProperty("browser_download_url").GetString();
        if (!Uri.TryCreate(urlText, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps
            || !string.Equals(uri.Host, "github.com", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("La URL del instalador publicada no es válida.");
        return uri;
    }

    private static string? GetAssetDigest(JsonElement asset)
    {
        if (!asset.TryGetProperty("digest", out var digestElement) || digestElement.ValueKind != JsonValueKind.String)
            return null;
        var digest = digestElement.GetString();
        return digest is not null && digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)
            ? digest["sha256:".Length..]
            : null;
    }

    private static async Task DownloadInstallerAsync(
        Uri uri, string destination, CancellationToken cancellationToken, IProgress<UpdateDownloadProgress>? progress)
    {
        using var response = await Http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength is > MaxInstallerBytes)
            throw new InvalidDataException("El instalador supera el tamaño máximo permitido.");

        await using var input = await response.Content.ReadAsStreamAsync(cancellationToken);
        await using var output = new FileStream(destination, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);
        var buffer = new byte[81920];
        long totalBytes = 0;
        var expectedBytes = response.Content.Headers.ContentLength;
        progress?.Report(new UpdateDownloadProgress(0, expectedBytes));
        int bytesRead;
        while ((bytesRead = await input.ReadAsync(buffer, cancellationToken)) > 0)
        {
            totalBytes += bytesRead;
            if (totalBytes > MaxInstallerBytes)
                throw new InvalidDataException("El instalador supera el tamaño máximo permitido.");
            await output.WriteAsync(buffer.AsMemory(0, bytesRead), cancellationToken);
            progress?.Report(new UpdateDownloadProgress(totalBytes, expectedBytes));
        }
        if (totalBytes == 0) throw new InvalidDataException("GitHub entregó un instalador vacío.");
    }
}

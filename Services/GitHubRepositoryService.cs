using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ArideevSunoPresence;

public sealed record GitHubRepository(
    string Name,
    string Description,
    string Metadata,
    string VersionLabel,
    string RepositoryUrl,
    string ReadmeUrl,
    string ReleasesUrl,
    string LanguageText = "Sin lenguaje indicado",
    string StarsText = "★ 0",
    string ForksText = "⑂ 0",
    string UpdatedText = "Fecha no disponible");

public sealed class GitHubRepositoryService
{
    private static readonly Uri RepositoriesUri =
        new("https://api.github.com/users/aariidev/repos?type=owner&per_page=100&sort=updated");
    private static readonly Uri RepositoriesPageUri =
        new("https://github.com/aariidev?tab=repositories");
    private static readonly HttpClient Http = CreateHttpClient();
    private static readonly string RepositoryCachePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Arideev", "SunoPresence", "repositories-cache.json");

    public async Task<IReadOnlyList<GitHubRepository>> GetRepositoriesAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var repositories = await LoadRepositoriesFromApiAsync(cancellationToken);
            SaveRepositoryCache(repositories);
            return repositories;
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidDataException or IOException)
        {
            try
            {
                var pageRepositories = await LoadRepositoriesFromProfilePageAsync(cancellationToken);
                if (pageRepositories.Count > 0)
                {
                    SaveRepositoryCache(pageRepositories);
                    return pageRepositories;
                }
            }
            catch (Exception pageEx) when (pageEx is HttpRequestException or InvalidDataException or IOException)
            {
                // Si la página pública tampoco responde, se usa la caché local.
            }

            var cached = TryReadRepositoryCache();
            if (cached.Count > 0) return cached;
            throw;
        }
    }

    private static async Task<IReadOnlyList<GitHubRepository>> LoadRepositoriesFromApiAsync(CancellationToken cancellationToken)
    {
        using var response = await Http.GetAsync(RepositoriesUri, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        if (document.RootElement.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException("GitHub devolvió una lista de repositorios no válida.");

        var pending = new List<(string Name, string Description, string Metadata, string RepositoryUrl, string ReadmeUrl, string ReleasesUrl, string LanguageText, string StarsText, string ForksText, string UpdatedText)>();
        foreach (var item in document.RootElement.EnumerateArray())
        {
            var name = ReadString(item, "name");
            var fullName = ReadString(item, "full_name");
            var htmlUrl = ReadString(item, "html_url");
            if (string.IsNullOrWhiteSpace(name)
                || !fullName.StartsWith("aariidev/", StringComparison.OrdinalIgnoreCase)
                || !Uri.TryCreate(htmlUrl, UriKind.Absolute, out var repositoryUri)
                || repositoryUri.Scheme != Uri.UriSchemeHttps
                || !string.Equals(repositoryUri.Host, "github.com", StringComparison.OrdinalIgnoreCase))
                continue;

            var description = ReadString(item, "description");
            var language = ReadString(item, "language");
            var stars = ReadInt32(item, "stargazers_count");
            var forks = ReadInt32(item, "forks_count");
            var updatedAt = ReadDateTimeOffset(item, "updated_at");
            var metadata = string.Join("  ·  ", new[]
            {
                string.IsNullOrWhiteSpace(language) ? "Sin lenguaje indicado" : language,
                $"★ {stars} estrellas",
                $"⑂ {forks} forks",
                updatedAt is null ? null : $"Actualizado {updatedAt.Value.ToLocalTime():dd/MM/yyyy}"
            }.Where(value => value is not null));
            var readmeUri = new UriBuilder(repositoryUri) { Query = "tab=readme-ov-file" }.Uri;
            var releasesUri = new Uri(repositoryUri, "releases");

            pending.Add((
                name,
                string.IsNullOrWhiteSpace(description) ? "Proyecto público de aarideev." : description,
                metadata,
                repositoryUri.AbsoluteUri,
                readmeUri.AbsoluteUri,
                releasesUri.AbsoluteUri,
                string.IsNullOrWhiteSpace(language) ? "Sin lenguaje indicado" : language,
                $"★ {stars}",
                $"⑂ {forks}",
                updatedAt is null ? "Fecha no disponible" : updatedAt.Value.ToLocalTime().ToString("dd/MM/yyyy")));
        }

        var repositories = new GitHubRepository[pending.Count];
        using var gate = new SemaphoreSlim(4);
        var tasks = pending.Select(async (item, index) =>
        {
            await gate.WaitAsync(cancellationToken);
            try
            {
                var versionLabel = await GetLatestReleaseLabelAsync(item.Name, cancellationToken);
                repositories[index] = new GitHubRepository(
                    item.Name,
                    item.Description,
                    item.Metadata,
                    versionLabel,
                    item.RepositoryUrl,
                    item.ReadmeUrl,
                    item.ReleasesUrl,
                    item.LanguageText,
                    item.StarsText,
                    item.ForksText,
                    item.UpdatedText);
            }
            finally
            {
                gate.Release();
            }
        });
        await Task.WhenAll(tasks);
        return repositories;
    }

    private static async Task<IReadOnlyList<GitHubRepository>> LoadRepositoriesFromProfilePageAsync(CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, RepositoriesPageUri);
        request.Headers.Accept.Clear();
        request.Headers.Accept.ParseAdd("text/html");
        using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();
        var html = await response.Content.ReadAsStringAsync(cancellationToken);
        var names = Regex.Matches(html, "href=\"/aariidev/([A-Za-z0-9._-]+)\"", RegexOptions.IgnoreCase)
            .Select(match => match.Groups[1].Value)
            .Where(name => !name.Equals("aariidev", StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (names.Count == 0)
            throw new InvalidDataException("La página pública de GitHub no devolvió repositorios.");

        var repositories = new GitHubRepository[names.Count];
        using var gate = new SemaphoreSlim(4);
        var tasks = names.Select(async (name, index) =>
        {
            await gate.WaitAsync(cancellationToken);
            try
            {
                var repositoryUri = new Uri($"https://github.com/aariidev/{name}");
                var versionLabel = await GetLatestReleaseLabelAsync(name, cancellationToken);
                repositories[index] = new GitHubRepository(
                    name,
                    "Proyecto público de aarideev.",
                    "Listado público de GitHub",
                    versionLabel,
                    repositoryUri.AbsoluteUri,
                    new UriBuilder(repositoryUri) { Query = "tab=readme-ov-file" }.Uri.AbsoluteUri,
                    new Uri(repositoryUri, "releases").AbsoluteUri,
                    "Ver en GitHub",
                    "★ —",
                    "⑂ —",
                    "Consulta la ficha");
            }
            finally
            {
                gate.Release();
            }
        });
        await Task.WhenAll(tasks);
        return repositories;
    }

    private static void SaveRepositoryCache(IReadOnlyList<GitHubRepository> repositories)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(RepositoryCachePath)!);
            File.WriteAllText(RepositoryCachePath, JsonSerializer.Serialize(repositories));
        }
        catch
        {
            // La caché es opcional.
        }
    }

    private static IReadOnlyList<GitHubRepository> TryReadRepositoryCache()
    {
        try
        {
            if (!File.Exists(RepositoryCachePath)) return [];
            return JsonSerializer.Deserialize<List<GitHubRepository>>(File.ReadAllText(RepositoryCachePath)) ?? [];
        }
        catch
        {
            return [];
        }
    }

    private static async Task<string> GetLatestReleaseLabelAsync(string repositoryName, CancellationToken cancellationToken)
    {
        try
        {
            var pageLabel = await GetLatestReleaseLabelFromPageAsync(repositoryName, cancellationToken);
            if (pageLabel is not null) return pageLabel;

            var uri = new Uri($"https://api.github.com/repos/aariidev/{Uri.EscapeDataString(repositoryName)}/releases/latest");
            using var response = await Http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (response.StatusCode == HttpStatusCode.NotFound)
                return "Esta no tiene una versión publicada, jo";
            if (!response.IsSuccessStatusCode)
                return "No se pudo leer la versión ahora";

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
            var tag = ReadString(document.RootElement, "tag_name").Trim();
            if (string.IsNullOrWhiteSpace(tag))
                return "Esta no tiene una versión publicada, jo";
            return tag.StartsWith("v", StringComparison.OrdinalIgnoreCase) ? tag : $"v{tag}";
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            return "No se pudo leer la versión ahora";
        }
    }

    private static async Task<string?> GetLatestReleaseLabelFromPageAsync(string repositoryName, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            $"https://github.com/aariidev/{Uri.EscapeDataString(repositoryName)}/releases/latest");
        request.Headers.Accept.Clear();
        request.Headers.Accept.ParseAdd("text/html");
        using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound)
            return "Esta no tiene una versión publicada, jo";

        var finalUri = response.RequestMessage?.RequestUri;
        if (finalUri is null) return null;
        var path = finalUri.AbsolutePath.TrimEnd('/');
        var marker = "/releases/tag/";
        var index = path.LastIndexOf(marker, StringComparison.OrdinalIgnoreCase);
        if (index < 0)
        {
            return path.EndsWith("/releases", StringComparison.OrdinalIgnoreCase)
                ? "Esta no tiene una versión publicada, jo"
                : null;
        }

        var tag = Uri.UnescapeDataString(path[(index + marker.Length)..]).Trim();
        if (string.IsNullOrWhiteSpace(tag))
            return "Esta no tiene una versión publicada, jo";
        return tag.StartsWith("v", StringComparison.OrdinalIgnoreCase) ? tag : $"v{tag}";
    }

    private static string ReadString(JsonElement element, string propertyName) =>
        element.TryGetProperty(propertyName, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? ""
            : "";

    private static int ReadInt32(JsonElement element, string propertyName) =>
        element.TryGetProperty(propertyName, out var value) && value.TryGetInt32(out var number)
            ? Math.Max(0, number)
            : 0;

    private static DateTimeOffset? ReadDateTimeOffset(JsonElement element, string propertyName) =>
        DateTimeOffset.TryParse(ReadString(element, propertyName), out var value) ? value : null;

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"SunoSync/{SyncVersion.syncV} (https://github.com/aariidev/DSsunoSync)");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }
}

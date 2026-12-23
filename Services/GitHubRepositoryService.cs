using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;

namespace ArideevSunoPresence;

public sealed record GitHubRepository(
    string Name,
    string Description,
    string Metadata,
    string VersionLabel,
    string RepositoryUrl,
    string ReadmeUrl,
    string ReleasesUrl);

public sealed class GitHubRepositoryService
{
    private static readonly Uri RepositoriesUri =
        new("https://api.github.com/users/aariidev/repos?type=owner&per_page=100&sort=updated");
    private static readonly HttpClient Http = CreateHttpClient();

    public async Task<IReadOnlyList<GitHubRepository>> GetRepositoriesAsync(CancellationToken cancellationToken = default)
    {
        using var response = await Http.GetAsync(RepositoriesUri, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        if (document.RootElement.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException("GitHub devolvió una lista de repositorios no válida.");

        var pending = new List<(string Name, string Description, string Metadata, string RepositoryUrl, string ReadmeUrl, string ReleasesUrl)>();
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
                releasesUri.AbsoluteUri));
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
                    item.ReleasesUrl);
            }
            finally
            {
                gate.Release();
            }
        });
        await Task.WhenAll(tasks);
        return repositories;
    }

    private static async Task<string> GetLatestReleaseLabelAsync(string repositoryName, CancellationToken cancellationToken)
    {
        try
        {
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

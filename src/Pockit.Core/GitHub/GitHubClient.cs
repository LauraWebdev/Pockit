using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Pockit.Core.Api;
using Pockit.Core.Json;

namespace Pockit.Core.GitHub;

/// <summary>A repository README</summary>
/// <param name="Markdown">The README text</param>
/// <param name="PageUrl">The README url</param>
public sealed record GitHubReadme(string Markdown, Uri? PageUrl);

/// <summary>A release of a GitHub repo</summary>
/// <param name="Body">The release notes as Markdown</param>
/// <param name="Assets">The files of the release</param>
public sealed record GitHubRelease(string? Name, string? TagName, DateTimeOffset? PublishedAt, string? Body, Uri? PageUrl, IReadOnlyList<GitHubAsset> Assets)
{
    public long DownloadCount => Assets.Sum(asset => asset.DownloadCount);
}

/// <param name="DownloadUrl">Matches the core library's <c>download_url</c></param>
/// <param name="Digest">The checksum as <c>sha256:hex</c>, or <see langword="null"/> for old files</param>
public sealed record GitHubAsset(string? Name, Uri? DownloadUrl, long DownloadCount, long Size = 0, string? Digest = null);

/// <summary>Reads READMEs, optionally uses the GitHub token</summary>
/// <param name="token">A GitHub PAT, or <see langword="null"/></param>
public sealed class GitHubClient(CachedApiClient api, Func<string?> token)
{
    public const string ApiUrl = "https://api.github.com";

    public static TimeSpan ReadmeMaxAge { get; } = TimeSpan.FromDays(1);

    public static TimeSpan ReleasesMaxAge { get; } = TimeSpan.FromHours(12);

    /// <exception cref="ApiException">GitHub can't be reached</exception>
    public async Task<ApiResult<GitHubReadme>> GetReadmeAsync(string owner, string repository, CancellationToken cancellationToken = default)
    {
        var url = $"{ApiUrl}/repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(repository)}/readme";
        var result = await GetAsync<ReadmeItem>(url, ReadmeMaxAge, cancellationToken).ConfigureAwait(false);
        return result.Map(item => new GitHubReadme(Decode(item), ParseHttpsUrl(item.HtmlUrl)));
    }

    /// <summary>The newest 100 releases</summary>
    /// <exception cref="ApiException">GitHub can't be reached</exception>
    public async Task<ApiResult<IReadOnlyList<GitHubRelease>>> GetReleasesAsync(string owner, string repository, CancellationToken cancellationToken = default)
    {
        var url = $"{ApiUrl}/repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(repository)}/releases?per_page=100";
        var result = await GetAsync<List<ReleaseItem?>>(url, ReleasesMaxAge, cancellationToken).ConfigureAwait(false);

        return result.Map<IReadOnlyList<GitHubRelease>>(items => items
            .OfType<ReleaseItem>()
            .Select(ToRelease)
            .OrderByDescending(release => release.PublishedAt)
            .ToArray());
    }

    /// <summary>The newest release that isn't a draft or prerelease</summary>
    /// <param name="maxAge">maxAge for caching</param>
    /// <exception cref="ApiException">GitHub can't be reached or the repo has no release</exception>
    public async Task<ApiResult<GitHubRelease>> GetLatestReleaseAsync(string owner, string repository, TimeSpan? maxAge = null, CancellationToken cancellationToken = default)
    {
        var url = $"{ApiUrl}/repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(repository)}/releases/latest";
        var result = await GetAsync<ReleaseItem>(url, maxAge ?? ReleasesMaxAge, cancellationToken).ConfigureAwait(false);
        return result.Map(ToRelease);
    }

    private async Task<ApiResult<T>> GetAsync<T>(string url, TimeSpan maxAge, CancellationToken cancellationToken)
    {
        var current = token();
        try
        {
            return await api.GetJsonAsync<T>(url, maxAge, PocketJson.Options, prepare: request => Prepare(request, current), cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch (ApiException e) when (!string.IsNullOrWhiteSpace(current) && e.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized)
        {
            // Try again without a token
            return await api.GetJsonAsync<T>(url, maxAge, PocketJson.Options, prepare: request => Prepare(request, null), cancellationToken: cancellationToken).ConfigureAwait(false);
        }
    }

    private static void Prepare(HttpRequestMessage request, string? token)
    {
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        request.Headers.Add("X-GitHub-Api-Version", "2022-11-28");
        if (!string.IsNullOrWhiteSpace(token))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Trim());
        }
    }

    private static string Decode(ReadmeItem item)
    {
        if (item.Content is null)
        {
            return string.Empty;
        }

        if (!string.Equals(item.Encoding, "base64", StringComparison.OrdinalIgnoreCase))
        {
            return item.Content;
        }

        // Remove line wraps
        var base64 = item.Content.Replace("\n", string.Empty).Replace("\r", string.Empty);
        return Encoding.UTF8.GetString(Convert.FromBase64String(base64));
    }

    private static GitHubRelease ToRelease(ReleaseItem item) =>
        new(item.Name, item.TagName, item.PublishedAt, item.Body, ParseHttpsUrl(item.HtmlUrl), (item.Assets ?? []).OfType<AssetItem>().Select(a => new GitHubAsset(a.Name, ParseHttpsUrl(a.BrowserDownloadUrl), a.DownloadCount, a.Size, a.Digest)).ToArray());

    private static Uri? ParseHttpsUrl(string? text)
    {
        return Uri.TryCreate(text, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps ? uri : null;
    }

    private sealed record ReadmeItem(string? Content, string? Encoding, string? HtmlUrl);

    private sealed record ReleaseItem(string? Name, string? TagName, DateTimeOffset? PublishedAt, string? Body, string? HtmlUrl, IReadOnlyList<AssetItem?>? Assets);

    private sealed record AssetItem(string? Name, string? BrowserDownloadUrl, long DownloadCount, long Size, string? Digest);
}

using Pockit.Core.Api;
using Pockit.Core.GitHub;
using Pockit.Core.Net;

namespace Pockit.Core.Updates;

public sealed record AppUpdateFile(string Name, Uri Url, long Size, FileChecksum Checksum);

/// <param name="Notes">The release notes as Markdown</param>
/// <param name="File">The file for this package</param>
public sealed record AppUpdate(AppVersion Version, string? Notes, Uri PageUrl, AppUpdateFile? File);

/// <param name="Update"><see langword="null"/> if package is up to date</param>
public sealed record AppUpdateCheck(AppUpdate? Update, DateTimeOffset CheckedAt, bool IsStale);

public sealed class AppUpdateClient(GitHubClient gitHub, AppInstallation installation, AppVersion current)
{
    public const string Owner = "LauraWebdev";
    public const string Repository = "Pockit";

    public static TimeSpan MaxAge { get; } = TimeSpan.FromDays(1);

    public static Uri LatestReleasePage { get; } = new($"https://github.com/{Owner}/{Repository}/releases/latest");

    public static Uri ReleasePage(AppVersion version) => new($"https://github.com/{Owner}/{Repository}/releases/tag/v{version}");

    /// <param name="refresh">Force refresh</param>
    /// <exception cref="ApiException">GitHub can't be reached</exception>
    public async Task<AppUpdateCheck> CheckAsync(bool refresh = false, CancellationToken cancellationToken = default)
    {
        var result = await gitHub.GetLatestReleaseAsync(Owner, Repository, refresh ? TimeSpan.Zero : MaxAge, cancellationToken).ConfigureAwait(false);
        var release = result.Value;
        var update = AppVersion.TryParse(release.TagName, out var version) && version.CompareTo(current) > 0
            ? new AppUpdate(version, release.Body, release.PageUrl ?? LatestReleasePage, FindFile(release, version))
            : null;
        return new AppUpdateCheck(update, result.FetchedAt, result.IsStale);
    }

    private AppUpdateFile? FindFile(GitHubRelease release, AppVersion version)
    {
        if (installation.AssetSuffix is not { } suffix)
        {
            return null;
        }

        const string prefix = "sha256:";
        var name = $"Pockit-{version}{suffix}";
        return release.Assets.FirstOrDefault(a => a.Name == name) is { DownloadUrl: { } url, Digest: { } digest } asset
            && digest.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                ? new AppUpdateFile(name, url, asset.Size, new FileChecksum(ChecksumKind.Sha256, digest[prefix.Length..]))
                : null;
    }
}

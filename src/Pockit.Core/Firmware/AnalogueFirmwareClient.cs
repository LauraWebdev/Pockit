using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Pockit.Core.Api;
using Pockit.Core.Storage;

namespace Pockit.Core.Firmware;

/// <summary>A firmware release listed by Analogue</summary>
/// <param name="Name">The version as Analogue writes it, eg: <c>2.6.0</c> or <c>1.1-beta-7</c></param>
/// <param name="Version">The parsed version, or <see langword="null"/> when it can't be compared (eg: <c>1.0B</c>)</param>
/// <param name="PublishedAt">When Analogue published it</param>
/// <param name="PageUrl">The release page on analogue.co</param>
public sealed record FirmwareRelease(string Name, FirmwareVersion? Version, DateTimeOffset PublishedAt, Uri PageUrl)
{
    public bool IsBeta => Name.Contains("beta", StringComparison.OrdinalIgnoreCase);
}

/// <summary>The download and release notes of one release</summary>
/// <param name="Name">The version name</param>
/// <param name="DownloadUrl">The firmware file, or <see langword="null"/> when Analogue offers none</param>
/// <param name="Md5">The MD5 checksum of the file as lowercase hex</param>
/// <param name="FileName">The file name, eg: <c>pocket_firmware_3_0.bin</c></param>
/// <param name="FileSize">The size, eg: <c>54.5MB</c></param>
/// <param name="ReleaseNotes">The release notes as Markdown</param>
public sealed partial record FirmwareDetails(string Name, Uri? DownloadUrl, string? Md5, string? FileName, string? FileSize, string ReleaseNotes)
{
    public bool CanDownload => DownloadUrl is not null && Md5 is not null && Md5Pattern().IsMatch(Md5) && FirmwareUpdate.IsFirmwareFileName(FileName);

    [GeneratedRegex("^[0-9a-fA-F]{32}$", RegexOptions.CultureInvariant)]
    private static partial Regex Md5Pattern();
}

/// <summary>
/// Reads and caches the firmware releases from analogue.co.
/// </summary>
public sealed class AnalogueFirmwareClient(CachedApiClient api)
{
    public const string BaseUrl = "https://www.analogue.co/support/pocket/firmware";

    public static TimeSpan ListMaxAge { get; } = TimeSpan.FromHours(24);

    public static TimeSpan DetailsMaxAge { get; } = TimeSpan.FromDays(30);

    public static Uri FirmwarePage { get; } = new(BaseUrl);

    /// <summary>All releases, newest first</summary>
    /// <param name="refresh">Force refresh, ignoring cache</param>
    /// <exception cref="ApiException">Server can't be reached and nothing is cached</exception>
    public async Task<ApiResult<IReadOnlyList<FirmwareRelease>>> GetReleasesAsync(bool refresh = false, CancellationToken cancellationToken = default)
    {
        var result = await api.GetJsonAsync<List<ListItem?>>($"{BaseUrl}/list", ListMaxAge, refresh: refresh, cancellationToken: cancellationToken)
            .ConfigureAwait(false);

        return result.Map<IReadOnlyList<FirmwareRelease>>(items => items
            .Select(ToRelease)
            .OfType<FirmwareRelease>()
            .OrderByDescending(release => release.PublishedAt)
            .ToArray());
    }

    /// <summary>The download and release notes of <paramref name="name"/></summary>
    /// <param name="name">The version name</param>
    /// <exception cref="ApiException">Server can't be reached and nothing is cached</exception>
    public async Task<ApiResult<FirmwareDetails>> GetDetailsAsync(string name, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var url = $"{BaseUrl}/{Uri.EscapeDataString(name)}/details";
        var result = await api.GetJsonAsync<DetailsItem>(url, DetailsMaxAge, cancellationToken: cancellationToken).ConfigureAwait(false);

        return result.Map(item => new FirmwareDetails(
            Name: string.IsNullOrWhiteSpace(item.Version) ? name : item.Version,
            DownloadUrl: ParseHttpsUrl(item.DownloadUrl),
            Md5: item.Md5?.ToLowerInvariant(),
            FileName: item.FileName,
            FileSize: item.FileSize,
            ReleaseNotes: item.ReleaseNotesMarkdown ?? string.Empty));
    }

    /// <summary>Parses a version name</summary>
    public static FirmwareVersion? ParseName(string name)
    {
        if (FirmwareVersion.TryParse(name, out var version))
        {
            return version;
        }

        // Analogue's API sometimes reports a patch version number (which needs to be dropped)
        return name.EndsWith(".0", StringComparison.Ordinal) && name.Count(c => c == '.') == 2 && FirmwareVersion.TryParse(name[..^2], out version) ? version : null;
    }

    private static FirmwareRelease? ToRelease(ListItem? item)
    {
        // Skip entries that can't be shown or opened
        if (item is null || string.IsNullOrWhiteSpace(item.Version) || item.PublishedAt is not { } publishedAt)
        {
            return null;
        }

        var name = item.Version.Trim();
        var page = ParseHttpsUrl(item.Url) ?? new Uri($"{BaseUrl}/{Uri.EscapeDataString(name)}");
        return new FirmwareRelease(name, ParseName(name), publishedAt, page);
    }

    private static Uri? ParseHttpsUrl(string? text)
    {
        return Uri.TryCreate(text, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps ? uri : null;
    }

    private sealed record ListItem(
        [property: JsonPropertyName("version")] string? Version,
        [property: JsonPropertyName("publishedAt")] DateTimeOffset? PublishedAt,
        [property: JsonPropertyName("url")] string? Url);

    private sealed record DetailsItem(
        [property: JsonPropertyName("version")] string? Version,
        [property: JsonPropertyName("download_url")] string? DownloadUrl,
        [property: JsonPropertyName("md5")] string? Md5,
        [property: JsonPropertyName("file_name")] string? FileName,
        [property: JsonPropertyName("file_size")] string? FileSize,
        [property: JsonPropertyName("release_notes_markdown")] string? ReleaseNotesMarkdown);
}

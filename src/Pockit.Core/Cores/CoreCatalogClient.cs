using System.Text.Json;
using System.Text.Json.Serialization;
using Pockit.Core.Api;
using Pockit.Core.Json;
using Pockit.Core.Platforms;

namespace Pockit.Core.Cores;

/// <summary>Where a core's source lives</summary>
/// <param name="Platform">The host</param>
/// <param name="Funding">Sponsor links</param>
public sealed record CoreRepository(string? Platform, string? Owner, string? Name, IReadOnlyDictionary<string, CoreFundingLinks>? Funding)
{
    public bool IsGitHub => string.Equals(Platform, "github", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(Owner) && !string.IsNullOrWhiteSpace(Name);

    public Uri? Url => IsGitHub ? new Uri($"https://github.com/{Owner}/{Name}") : null;

    public IReadOnlyList<Uri> SponsorLinks => (Funding?.Values ?? [])
        .SelectMany(links => links.Urls)
        .Select(url => Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps ? uri : null)
        .OfType<Uri>()
        .Distinct()
        .ToArray();
}

[JsonConverter(typeof(CoreFundingLinksConverter))]
public sealed record CoreFundingLinks(IReadOnlyList<string> Urls);

/// <summary>One release of a core in the openFPGA library</summary>
/// <param name="DownloadUrl">The release ZIP</param>
/// <param name="RequiresLicense">The core needs a license file at the root of the card</param>
public sealed record CoreRelease(Uri DownloadUrl, bool RequiresLicense, CoreMetadata Metadata, CoreFramework Framework, IReadOnlyList<DataSlot> DataSlots, CoreUpdaters? Updaters)
{
    public string Version => Metadata.Version ?? "?";

    public int RequiredFileCount => DataSlots.Count(slot => !string.IsNullOrWhiteSpace(slot.Filename));
}

/// <summary>A core in the openFPGA library</summary>
/// <param name="Releases">Newest first sorted</param>
public sealed record CatalogCore(string Id, CoreRepository Repository, IReadOnlyList<CoreRelease> Releases)
{
    public CoreRelease Latest => Releases[0];

    public string Author => Latest.Metadata.Author ?? Id.Split('.')[0];

    public string Name => Latest.Metadata.Shortname ?? (Id.Contains('.') ? Id[(Id.IndexOf('.') + 1)..] : Id);

    public bool IsAnalogizer => Id.EndsWith("_Analogizer", StringComparison.OrdinalIgnoreCase);

    public IReadOnlyList<string> Replaces => Latest.Updaters?.Previous?.Select(p => p.Id).OfType<string>().ToArray() ?? [];

    public IReadOnlyList<string> DeclaredAi => Latest.Updaters?.DeclareAi?.Where(t => !string.IsNullOrWhiteSpace(t)).ToArray() ?? [];
}

/// <summary>
/// Reads the openFPGA core library
/// </summary>
public sealed class CoreCatalogClient(CachedApiClient api)
{
    public const string BaseUrl = "https://openfpga-library.github.io/analogue-pocket";

    public const string CoresUrl = $"{BaseUrl}/api/v3/cores.json";

    public const string PlatformsUrl = $"{BaseUrl}/api/v3/platforms.json";

    public static TimeSpan CoresMaxAge { get; } = TimeSpan.FromMinutes(60);

    public static TimeSpan PlatformsMaxAge { get; } = TimeSpan.FromHours(24);

    public static TimeSpan ImageMaxAge { get; } = TimeSpan.FromDays(7);

    public static Uri AuthorImageUrl(string coreId) => new($"{BaseUrl}/assets/images/authors/{Uri.EscapeDataString(coreId)}.png");

    public static Uri PlatformImageUrl(string platformId) => new($"{BaseUrl}/assets/images/platforms/{Uri.EscapeDataString(platformId)}.png");

    /// <summary>All cores with at least one release, sorted by id</summary>
    /// <param name="refresh">Force refresh without cache</param>
    /// <exception cref="ApiException">Server can't be reached and nothing is cached</exception>
    public async Task<ApiResult<IReadOnlyList<CatalogCore>>> GetCoresAsync(bool refresh = false, CancellationToken cancellationToken = default)
    {
        var result = await api.GetJsonAsync<ListFile<CoreItem>>(CoresUrl, CoresMaxAge, PocketJson.Options, refresh, cancellationToken: cancellationToken).ConfigureAwait(false);

        return result.Map<IReadOnlyList<CatalogCore>>(file => (file.Data ?? [])
            .Select(ToCore)
            .OfType<CatalogCore>()
            .OrderBy(core => core.Id, StringComparer.OrdinalIgnoreCase)
            .ToArray());
    }

    /// <summary>All platforms by id</summary>
    /// <exception cref="ApiException">Server can't be reached</exception>
    public async Task<ApiResult<IReadOnlyDictionary<string, PlatformInfo>>> GetPlatformsAsync(bool refresh = false, CancellationToken cancellationToken = default)
    {
        var result = await api.GetJsonAsync<ListFile<PlatformItem>>(PlatformsUrl, PlatformsMaxAge, PocketJson.Options, refresh, cancellationToken: cancellationToken).ConfigureAwait(false);

        return result.Map<IReadOnlyDictionary<string, PlatformInfo>>(file => (file.Data ?? [])
            .Where(item => !string.IsNullOrWhiteSpace(item?.Id))
            .DistinctBy(item => item!.Id, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(item => item!.Id!, item => new PlatformInfo(item!.Id!, item.Name, item.Category, item.Manufacturer, item.Year), StringComparer.OrdinalIgnoreCase));
    }

    /// <summary>The author image PNG</summary>
    /// <exception cref="ApiException">Server can't be reached</exception>
    public async Task<byte[]> GetAuthorImageAsync(string coreId, CancellationToken cancellationToken = default)
    {
        var result = await api.GetBytesAsync(AuthorImageUrl(coreId).ToString(), ImageMaxAge, cancellationToken: cancellationToken).ConfigureAwait(false);
        return result.Value;
    }

    /// <summary>The platform banner PNG</summary>
    /// <exception cref="ApiException">Server can't be reached</exception>
    public async Task<byte[]> GetPlatformImageAsync(string platformId, CancellationToken cancellationToken = default)
    {
        var result = await api.GetBytesAsync(PlatformImageUrl(platformId).ToString(), ImageMaxAge, cancellationToken: cancellationToken).ConfigureAwait(false);
        return result.Value;
    }

    private static CatalogCore? ToCore(CoreItem? item)
    {
        if (item is null || string.IsNullOrWhiteSpace(item.Id))
        {
            return null;
        }

        var releases = (item.Releases ?? []).Select(ToRelease).OfType<CoreRelease>().ToArray();
        return releases.Length == 0 ? null : new CatalogCore(item.Id, item.Repository ?? new CoreRepository(null, null, null, null), releases);
    }

    private static CoreRelease? ToRelease(ReleaseItem? item)
    {
        // A release that can't be installed is skipped
        if (item?.Core?.Metadata is not { } metadata || !Uri.TryCreate(item.DownloadUrl, UriKind.Absolute, out var url) || url.Scheme != Uri.UriSchemeHttps)
        {
            return null;
        }

        return new CoreRelease(url, item.RequiresLicense, metadata, item.Core.Framework ?? new CoreFramework(), item.Data?.DataSlots ?? [], item.Updaters);
    }

    private sealed record ListFile<T>(IReadOnlyList<T?>? Data);

    private sealed record CoreItem(string? Id, CoreRepository? Repository, IReadOnlyList<ReleaseItem?>? Releases);

    private sealed record ReleaseItem(string? DownloadUrl, bool RequiresLicense, ReleaseCore? Core, ReleaseData? Data, CoreUpdaters? Updaters);

    private sealed record ReleaseCore(CoreMetadata? Metadata, CoreFramework? Framework);

    private sealed record ReleaseData(IReadOnlyList<DataSlot>? DataSlots);

    private sealed record PlatformItem(string? Id, string? Name, string? Category, string? Manufacturer, int? Year);
}

public sealed class CoreFundingLinksConverter : JsonConverter<CoreFundingLinks>
{
    public override CoreFundingLinks Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        using var document = JsonDocument.ParseValue(ref reader);
        var root = document.RootElement;
        return root.ValueKind switch
        {
            JsonValueKind.String => new CoreFundingLinks([root.GetString()!]),
            JsonValueKind.Array => new CoreFundingLinks(root.EnumerateArray()
                .Where(e => e.ValueKind == JsonValueKind.String)
                .Select(e => e.GetString()!)
                .ToArray()),
            _ => new CoreFundingLinks([]),
        };
    }

    public override void Write(Utf8JsonWriter writer, CoreFundingLinks value, JsonSerializerOptions options) =>
        JsonSerializer.Serialize(writer, value.Urls, options);
}

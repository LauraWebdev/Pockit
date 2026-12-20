using System.IO.Compression;
using Pockit.Core.Api;
using Pockit.Core.Images;
using Pockit.Core.Json;
using Pockit.Core.Net;

namespace Pockit.Core.Platforms;

/// <summary>A community pack of platform images and platform JSON</summary>
/// <param name="Source">The base URL</param>
public sealed record PlatformPack(string Source, string Owner, string Repository, string? Variant, IReadOnlyList<string> ImagePlatforms, IReadOnlyList<string> DataPlatforms)
{
    public string VariantName => string.IsNullOrWhiteSpace(Variant) ? "default" : Variant;

    /// <summary>The folder of the pack in <c>platforms.zip</c></summary>
    public string Folder => $"{Owner}__{Repository}__{VariantName}";

    public bool HasImage(string platformId) => ImagePlatforms.Contains(platformId, StringComparer.OrdinalIgnoreCase);

    public bool HasData(string platformId) => DataPlatforms.Contains(platformId, StringComparer.OrdinalIgnoreCase);
}

/// <summary>Packs from all sources</summary>
/// <param name="FailedSources">Sources that couldn't be reached</param>
public sealed record PlatformPackList(IReadOnlyList<PlatformPack> Packs, IReadOnlyList<string> FailedSources);

/// <summary>
/// Reads image and data packs
/// </summary>
public sealed class PlatformPackClient(CachedApiClient api, FileDownloader downloader, string cacheFolder, TimeProvider time)
{
    public const string DefaultSource = "https://neil-morrison44.github.io/pocket-sync";

    public static TimeSpan MaxAge { get; } = TimeSpan.FromHours(24);

    private readonly ZipCache _cache = new(downloader, Path.Combine(cacheFolder, "packs"), time);

    private readonly Dictionary<string, Task<string>> _zips = new(StringComparer.OrdinalIgnoreCase);

    public static string ListUrl(string source) => $"{Normalize(source)}/image_packs.json";

    public static string ZipUrl(string source) => $"{Normalize(source)}/platforms.zip";

    public static string Normalize(string source) => source.Trim().TrimEnd('/');

    /// <summary>Lists the packs of every source</summary>
    public async Task<PlatformPackList> GetPacksAsync(IEnumerable<string> sources, CancellationToken cancellationToken = default)
    {
        var packs = new List<PlatformPack>();
        var failed = new List<string>();
        foreach (var source in sources.Select(Normalize).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                var result = await api.GetJsonAsync<IReadOnlyList<PackItem?>>(ListUrl(source), MaxAge, PocketJson.Options, cancellationToken: cancellationToken).ConfigureAwait(false);
                packs.AddRange(result.Value
                    .Where(item => !string.IsNullOrWhiteSpace(item?.Owner) && !string.IsNullOrWhiteSpace(item.Repository))
                    .Select(item => new PlatformPack(source, item!.Owner!, item.Repository!, item.Variant, item.ImagePlatforms ?? [], item.DataPlatforms ?? [])));
            }
            catch (ApiException)
            {
                failed.Add(source);
            }
        }

        return new PlatformPackList(packs, failed);
    }

    /// <summary>The platform image of a pack</summary>
    /// <returns>The image, or <see langword="null"/> when the pack has none or it's broken</returns>
    /// <exception cref="ApiException">The pack files can't be downloaded</exception>
    public async Task<PocketImage?> GetImageAsync(PlatformPack pack, string platformId, CancellationToken cancellationToken = default)
    {
        var data = await ReadEntryAsync(pack, $"{pack.Folder}/Platforms/_images/{platformId}.bin", cancellationToken).ConfigureAwait(false);
        try
        {
            return data is null ? null : PocketImage.Decode(data, PocketImage.PlatformWidth, PocketImage.PlatformHeight);
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }

    /// <summary>The platform JSON of a pack</summary>
    /// <returns>The platform, or <see langword="null"/> when the pack has none or it's broken</returns>
    /// <exception cref="ApiException">The pack files can't be downloaded</exception>
    public async Task<PlatformInfo?> GetDataAsync(PlatformPack pack, string platformId, CancellationToken cancellationToken = default)
    {
        var data = await ReadEntryAsync(pack, $"{pack.Folder}/Platforms/{platformId}.json", cancellationToken).ConfigureAwait(false);
        try
        {
            return data is null ? null : await PlatformInfo.ReadAsync(new MemoryStream(data), platformId, cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }

    private async Task<byte[]?> ReadEntryAsync(PlatformPack pack, string entryName, CancellationToken cancellationToken)
    {
        var zipPath = await GetZipAsync(pack.Source).ConfigureAwait(false);
        try
        {
            await using var zip = await ZipFile.OpenReadAsync(zipPath, cancellationToken).ConfigureAwait(false);
            if (zip.GetEntry(entryName) is not { } entry)
            {
                return null;
            }

            await using var stream = await entry.OpenAsync(cancellationToken).ConfigureAwait(false);
            using var buffer = new MemoryStream();
            await stream.CopyToAsync(buffer, cancellationToken).ConfigureAwait(false);
            return buffer.ToArray();
        }
        catch (InvalidDataException e)
        {
            lock (_zips)
            {
                _zips.Remove(pack.Source);
            }

            File.Delete(zipPath);
            throw new ApiException($"{ZipUrl(pack.Source)} is damaged: {e.Message}", e);
        }
    }

    /// <summary>Downloads <c>platforms.zip</c> once per source</summary>
    private Task<string> GetZipAsync(string source)
    {
        lock (_zips)
        {
            if (!_zips.TryGetValue(source, out var task) || task.IsFaulted || task.IsCanceled)
            {
                task = _cache.GetAsync(new Uri(ZipUrl(source)), MaxAge);
                _zips[source] = task;
            }

            return task;
        }
    }

    private sealed record PackItem(string? Owner, string? Repository, string? Variant, IReadOnlyList<string>? ImagePlatforms, IReadOnlyList<string>? DataPlatforms);
}

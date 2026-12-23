using System.IO.Compression;
using Pockit.Core.Api;
using Pockit.Core.GitHub;
using Pockit.Core.Net;

namespace Pockit.Core.Palettes;

/// <summary>A palette from the community collection</summary>
/// <param name="RelativePath">The path below the palettes folder</param>
public sealed record CommunityPalette(string RelativePath, GbPalette Palette);

/// <summary>The palettes of a release</summary>
/// <param name="IsStale">GitHub couldn't be reached, the release is from the cache</param>
/// <param name="FetchedAt">When GitHub sent the release</param>
public sealed record PaletteCatalog(GitHubRelease Release, IReadOnlyList<CommunityPalette> Palettes, bool IsStale, DateTimeOffset FetchedAt);

/// <summary>Reads the palettes of the newest openfpga-palettes release on GitHub</summary>
public sealed class PaletteCatalogClient(GitHubClient gitHub, FileDownloader downloader, string cacheFolder)
{
    public const string Owner = "davewongillies";
    public const string Repository = "openfpga-palettes";

    private readonly ZipCache _zips = new(downloader, Path.Combine(cacheFolder, "palettes"));

    public static Uri RepositoryUrl { get; } = new($"https://github.com/{Owner}/{Repository}");

    /// <summary>Downloads the release ZIP once and reads its palettes</summary>
    /// <exception cref="ApiException">GitHub can't be reached, or the release has no palettes</exception>
    /// <exception cref="OperationCanceledException">Cancelled</exception>
    public async Task<PaletteCatalog> GetAsync(CancellationToken cancellationToken = default)
    {
        var release = await gitHub.GetLatestReleaseAsync(Owner, Repository, cancellationToken: cancellationToken).ConfigureAwait(false);
        var zipUrl = release.Value.Assets.FirstOrDefault(a => a.Name?.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) == true)?.DownloadUrl
                     ?? throw new ApiException($"The release {release.Value.TagName} of {Owner}/{Repository} has no ZIP file.");

        // Each release has its own file, so a cached one never gets old
        var zipPath = await _zips.GetAsync(zipUrl, cancellationToken: cancellationToken).ConfigureAwait(false);
        _zips.DeleteAllBut(zipUrl);

        var palettes = await Task.Run(() => ReadZip(zipPath), cancellationToken).ConfigureAwait(false);
        if (palettes.Count == 0)
        {
            throw new ApiException($"{zipUrl} has no palettes.");
        }

        return new PaletteCatalog(release.Value, palettes, release.IsStale, release.FetchedAt);
    }

    /// <summary>The <c>.pal</c> files in the ZIP</summary>
    /// <exception cref="ApiException">The ZIP is damaged</exception>
    public static IReadOnlyList<CommunityPalette> ReadZip(string zipPath)
    {
        try
        {
            using var zip = ZipFile.OpenRead(zipPath);
            var palettes = new List<CommunityPalette>();
            foreach (var entry in zip.Entries)
            {
                var path = entry.FullName.Replace('\\', '/');
                var name = path.Split('/')[^1];
                if (name.StartsWith('.') || !name.EndsWith(PaletteLibrary.Extension, StringComparison.OrdinalIgnoreCase) || entry.Length != GbPalette.FileLength)
                {
                    continue;
                }

                var start = path.LastIndexOf("/" + PaletteLibrary.DefaultFolderName + "/", StringComparison.OrdinalIgnoreCase);
                var relative = start < 0 ? path : path[(start + PaletteLibrary.DefaultFolderName.Length + 2)..];
                if (!PaletteLibrary.IsValidFolder(PaletteLibrary.FolderOf(relative)) || !PaletteLibrary.IsValidName(PaletteLibrary.NameOf(relative)))
                {
                    continue;
                }

                using var stream = entry.Open();
                var data = new byte[GbPalette.FileLength];
                stream.ReadExactly(data);
                try
                {
                    palettes.Add(new CommunityPalette(relative, GbPalette.Read(data)));
                }
                catch (InvalidDataException)
                {
                    // Not a palette
                }
            }

            return palettes;
        }
        catch (InvalidDataException e)
        {
            File.Delete(zipPath);
            throw new ApiException($"{Path.GetFileName(zipPath)} is damaged: {e.Message}", e);
        }
    }
}

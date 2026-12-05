using Pockit.Core.Json;
using Pockit.Core.Storage;

namespace Pockit.Core.Platforms;

/// <summary>A platform that cores play, eg: <c>snes</c></summary>
/// <param name="Id">The lowercase id, eg: <c>snes</c></param>
/// <param name="IsArchived">The file is in <c>Platforms/_archive</c>, so the Analogue Pocket hides it</param>
public sealed record PlatformInfo(string Id, string? Name, string? Category, string? Manufacturer, int? Year, bool IsArchived = false)
{
    public string DisplayName => string.IsNullOrWhiteSpace(Name) ? Id : Name;

    /// <summary>Reads <c>Platforms/{id}.json</c>, or <c>Platforms/_archive/{id}.json</c> when archived</summary>
    /// <returns>The platform, or <see langword="null"/></returns>
    public static async Task<PlatformInfo?> LoadAsync(PocketPaths paths, string id, CancellationToken cancellationToken = default)
    {
        foreach (var (path, archived) in new[] { (paths.Platform(id), false), (paths.ArchivedPlatform(id), true) })
        {
            try
            {
                var file = await PocketJson.ReadFileAsync<PlatformFile>(path, cancellationToken).ConfigureAwait(false);
                if (file?.Platform is { } platform)
                {
                    return new PlatformInfo(id, platform.Name, platform.Category, platform.Manufacturer, platform.Year, archived);
                }
            }
            catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException)
            {
                System.Diagnostics.Trace.TraceWarning($"Platform {id} can't be read: {e.Message}");
            }
        }

        return null;
    }

    /// <summary>Reads every platform in <c>Platforms</c> and <c>Platforms/_archive</c>, sorted by id</summary>
    /// <exception cref="IOException">The card can't be read</exception>
    /// <exception cref="UnauthorizedAccessException">The card can't be read</exception>
    public static async Task<IReadOnlyList<PlatformInfo>> LoadAllAsync(PocketPaths paths, CancellationToken cancellationToken = default)
    {
        var ids = new[] { paths.Platforms, paths.ArchivedPlatforms }
            .Where(Directory.Exists)
            .SelectMany(folder => Directory.EnumerateFiles(folder, "*.json"))
            .Select(Path.GetFileNameWithoutExtension)
            .OfType<string>()
            .Where(id => !id.StartsWith('.'))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var platforms = new List<PlatformInfo>(ids.Length);
        foreach (var id in ids)
        {
            // A file that can't be read still shows, by its id
            platforms.Add(await LoadAsync(paths, id, cancellationToken).ConfigureAwait(false) ?? new PlatformInfo(id, null, null, null, null, !File.Exists(paths.Platform(id))));
        }

        return platforms;
    }

    private sealed record PlatformFile(PlatformContent? Platform);

    private sealed record PlatformContent(string? Name, string? Category, string? Manufacturer, int? Year);
}

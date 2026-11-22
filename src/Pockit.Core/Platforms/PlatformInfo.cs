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

    private sealed record PlatformFile(PlatformContent? Platform);

    private sealed record PlatformContent(string? Name, string? Category, string? Manufacturer, int? Year);
}

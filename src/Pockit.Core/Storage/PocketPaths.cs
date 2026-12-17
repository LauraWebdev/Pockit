namespace Pockit.Core.Storage;

/// <summary>
/// Library of paths used by the Analogue Pocket
/// </summary>
/// <param name="Root">The storage root, eg: <c>E:\</c></param>
public sealed record PocketPaths(string Root)
{
    public const string CommonFolder = "common";

    public string Cores => Path.Combine(Root, "Cores");

    public string Assets => Path.Combine(Root, "Assets");

    public string Platforms => Path.Combine(Root, "Platforms");

    public string ArchivedPlatforms => Path.Combine(Platforms, "_archive");

    public string PlatformImages => Path.Combine(Platforms, "_images");

    public string Presets => Path.Combine(Root, "Presets");

    public string Settings => Path.Combine(Root, "Settings");

    public string Saves => Path.Combine(Root, "Saves");

    public string Memories => Path.Combine(Root, "Memories");

    public string Screenshots => Path.Combine(Memories, "Screenshots");

    public string SaveStates => Path.Combine(Memories, "Save States");

    /// <summary><c>Cores/{coreId}</c></summary>
    public string Core(string coreId) => Path.Combine(Cores, CheckName(coreId));

    /// <summary><c>Presets/{coreId}</c></summary>
    public string CorePresets(string coreId) => Path.Combine(Presets, CheckName(coreId));

    /// <summary><c>Settings/{coreId}</c></summary>
    public string CoreSettings(string coreId) => Path.Combine(Settings, CheckName(coreId));

    /// <summary><c>Platforms/{platformId}.json</c></summary>
    public string Platform(string platformId) => Path.Combine(Platforms, CheckName(platformId) + ".json");

    /// <summary><c>Platforms/_archive/{platformId}.json</c></summary>
    public string ArchivedPlatform(string platformId) => Path.Combine(ArchivedPlatforms, CheckName(platformId) + ".json");

    /// <summary><c>Platforms/_images/{platformId}.bin</c></summary>
    public string PlatformImage(string platformId) => Path.Combine(PlatformImages, CheckName(platformId) + ".bin");

    /// <summary><c>Assets/{platformId}/common</c> or <c>Assets/{platformId}/{coreId}</c> for files only one core uses</summary>
    public string PlatformAssets(string platformId, string? coreId = null) =>
        Path.Combine(Assets, CheckName(platformId), coreId is null ? CommonFolder : CheckName(coreId));

    /// <summary><c>Saves/{platformId}</c></summary>
    public string PlatformSaves(string platformId) => Path.Combine(Saves, CheckName(platformId));

    /// <summary>The path of <paramref name="fullPath"/> relative to the root with forward slashes, eg: <c>Cores/agg23.SNES/core.json</c></summary>
    public string Relative(string fullPath) => Path.GetRelativePath(Root, fullPath).Replace('\\', '/');

    /// <summary>Joins a path relative to the root</summary>
    /// <exception cref="ArgumentException">The path leaves the root</exception>
    public string Resolve(string relativePath)
    {
        var root = Path.GetFullPath(Root);
        var full = Path.GetFullPath(Path.Combine(root, relativePath.Replace('/', Path.DirectorySeparatorChar)));
        var rootWithSeparator = Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar;
        if (!full.StartsWith(rootWithSeparator, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException($"'{relativePath}' is outside of {Root}.", nameof(relativePath));
        }

        return full;
    }

    /// <summary>Ids from files and the web become folder names, so they must not contain separators or ".."</summary>
    private static string CheckName(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name is "." or ".." || name.IndexOfAny(['/', '\\', ':']) >= 0 || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            throw new ArgumentException($"'{name}' can't be used as a folder name.", nameof(name));
        }

        return name;
    }
}

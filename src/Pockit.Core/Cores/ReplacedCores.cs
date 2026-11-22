using Pockit.Core.Storage;

namespace Pockit.Core.Cores;

/// <summary>An installed core that a newer core replaces</summary>
/// <param name="OldId">The installed core</param>
/// <param name="OldPlatformId">The platform of the old core's assets and saves</param>
/// <param name="NewId">The core that replaces it</param>
/// <param name="NewPlatformId">The platform of the new core</param>
public sealed record CoreReplacement(string OldId, string OldPlatformId, string NewId, string NewPlatformId);

/// <summary>
/// Finds cores that a new core replaces (from <c>updaters.json</c>) and moves their assets, saves and settings to it
/// </summary>
public static class ReplacedCores
{
    /// <summary>The installed cores that <paramref name="newId"/> replaces</summary>
    public static async Task<IReadOnlyList<CoreReplacement>> FindAsync(PocketPaths paths, string newId, CancellationToken cancellationToken = default)
    {
        var folder = paths.Core(newId);
        var updaters = await CoreFiles.ReadUpdatersAsync(folder, cancellationToken).ConfigureAwait(false);
        if (updaters?.Previous is not { Count: > 0 } previous)
        {
            return [];
        }

        string? newPlatform;
        try
        {
            newPlatform = (await CoreFiles.ReadCoreJsonAsync(folder, cancellationToken).ConfigureAwait(false)).Metadata.MainPlatformId;
        }
        catch (Exception e) when (e is InvalidDataException or IOException)
        {
            return [];
        }

        if (newPlatform is null)
        {
            return [];
        }

        return previous
            .Where(p => p.Id is { } id && !id.Equals(newId, StringComparison.OrdinalIgnoreCase) && IsSafeId(id) && Directory.Exists(paths.Core(id)))
            .Select(p => new CoreReplacement(p.Id!, string.IsNullOrWhiteSpace(p.PlatformId) ? newPlatform : p.PlatformId, newId, newPlatform))
            .Where(r => IsSafeId(r.OldPlatformId))
            .DistinctBy(r => r.OldId, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    /// <summary>Moves assets, saves and settings to the new core and deletes the old core</summary>
    /// <exception cref="IOException">The card can't be written</exception>
    /// <exception cref="UnauthorizedAccessException">The card can't be written</exception>
    public static Task MigrateAsync(PocketPaths paths, CoreReplacement replacement, CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            MoveContents(paths.PlatformAssets(replacement.OldPlatformId, replacement.OldId), paths.PlatformAssets(replacement.NewPlatformId, replacement.NewId), cancellationToken);
            MoveContents(Path.Combine(paths.PlatformSaves(replacement.OldPlatformId), replacement.OldId), Path.Combine(paths.PlatformSaves(replacement.NewPlatformId), replacement.NewId), cancellationToken);
            MoveContents(paths.CoreSettings(replacement.OldId), paths.CoreSettings(replacement.NewId), cancellationToken);

            var oldCore = paths.Core(replacement.OldId);
            if (Directory.Exists(oldCore))
            {
                Directory.Delete(oldCore, recursive: true);
            }
        }, cancellationToken);
    }

    private static void MoveContents(string from, string to, CancellationToken cancellationToken)
    {
        if (!Directory.Exists(from) || string.Equals(Path.GetFullPath(from), Path.GetFullPath(to), StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories).ToArray())
        {
            cancellationToken.ThrowIfCancellationRequested();
            var target = Path.Combine(to, Path.GetRelativePath(from, file));
            if (File.Exists(target))
            {
                continue; // Never overwrite saves
            }

            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Move(file, target);
        }

        // Remove what is left, except files that weren't moved
        foreach (var directory in Directory.EnumerateDirectories(from, "*", SearchOption.AllDirectories).OrderByDescending(d => d.Length).Append(from))
        {
            if (!Directory.EnumerateFileSystemEntries(directory).Any())
            {
                Directory.Delete(directory);
            }
        }
    }

    private static bool IsSafeId(string id) => !string.IsNullOrWhiteSpace(id) && id is not "." and not ".." && id.IndexOfAny(['/', '\\', ':']) < 0;
}

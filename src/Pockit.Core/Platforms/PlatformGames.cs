using Pockit.Core.Cores;
using Pockit.Core.Storage;

namespace Pockit.Core.Platforms;

/// <summary>A core that uses a platform</summary>
/// <param name="Extensions">File types of the game slot</param>
/// <param name="HasOwnFolder">Its games are in <c>Assets/{platform}/{coreId}</c></param>
public sealed record PlatformCore(InstalledCore Core, IReadOnlyList<string> Extensions, bool HasOwnFolder);

/// <summary>A folder in <c>Assets/{platform}</c> with games</summary>
/// <param name="RelativePath">Relative to the root, eg: <c>Assets/snes/common</c></param>
/// <param name="CoreId">The core that reads it, or <see langword="null"/> for <c>common</c></param>
public sealed record GameFolder(string RelativePath, string? CoreId, int GameCount, long Bytes);

/// <summary>The games of a platform</summary>
/// <param name="Extensions">File types of all cores combined, sorted</param>
/// <param name="GameCount">Files in <c>Assets/{platform}</c> with one of <paramref name="Extensions"/>, without BIOS files</param>
/// <param name="Bytes">Size of <c>Assets/{platform}</c></param>
public sealed record PlatformGames(string PlatformId, IReadOnlyList<PlatformCore> Cores, IReadOnlyList<string> Extensions, int GameCount, long Bytes, IReadOnlyList<GameFolder> Folders)
{
    public bool HasCores => Cores.Count > 0;

    /// <summary>Finds the cores of a platform and counts its games</summary>
    /// <param name="cores">The installed cores</param>
    /// <exception cref="IOException">The card can't be read</exception>
    /// <exception cref="UnauthorizedAccessException">The card can't be read</exception>
    public static async Task<PlatformGames> ScanAsync(PocketPaths paths, string platformId, IReadOnlyList<InstalledCore> cores, CancellationToken cancellationToken = default)
    {
        var users = new List<PlatformCore>();
        var biosFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var core in cores.Where(c => c.Metadata.PlatformIds?.Contains(platformId, StringComparer.OrdinalIgnoreCase) == true))
        {
            IReadOnlyList<DataSlot> slots;
            try
            {
                slots = await CoreFiles.ReadDataSlotsAsync(paths.Core(core.Id), cancellationToken).ConfigureAwait(false);
            }
            catch (InvalidDataException)
            {
                slots = [];
            }

            biosFiles.UnionWith(slots.SelectMany(s => (s.AlternateFilenames ?? []).Prepend(s.Filename)).OfType<string>());

            // Games are read from the main platform only
            var isMain = string.Equals(core.Metadata.MainPlatformId, platformId, StringComparison.OrdinalIgnoreCase);
            var gameSlot = isMain ? GameSlot(slots) : null;
            users.Add(new PlatformCore(core, Normalize(gameSlot?.Extensions), gameSlot?.Parameters.CoreSpecific == true));
        }

        var extensions = users.SelectMany(u => u.Extensions).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToArray();
        var root = Path.Combine(paths.Assets, platformId);
        var (count, bytes) = Count(root, extensions, biosFiles);

        var folders = new List<GameFolder>();
        if (users.Any(u => u.Extensions.Count > 0 && !u.HasOwnFolder))
        {
            var common = paths.PlatformAssets(platformId);
            var shared = users.Where(u => !u.HasOwnFolder).SelectMany(u => u.Extensions).ToArray();
            var (commonCount, commonBytes) = Count(common, shared, biosFiles);
            folders.Add(new GameFolder(paths.Relative(common), null, commonCount, commonBytes));
        }

        foreach (var user in users.Where(u => u.HasOwnFolder))
        {
            var folder = paths.PlatformAssets(platformId, user.Core.Id);
            var (folderCount, folderBytes) = Count(folder, user.Extensions, biosFiles);
            folders.Add(new GameFolder(paths.Relative(folder), user.Core.Id, folderCount, folderBytes));
        }

        return new PlatformGames(platformId, users, extensions, count, bytes, folders);
    }

    /// <summary>The first slot with file types that is required or named like <c>Slot 1</c></summary>
    public static DataSlot? GameSlot(IReadOnlyList<DataSlot> slots) => slots.FirstOrDefault(s =>
        s.Extensions is { Count: > 0 } && (s.Required || s.Name?.StartsWith("slot", StringComparison.OrdinalIgnoreCase) == true));

    private static string[] Normalize(IReadOnlyList<string>? extensions) =>
        (extensions ?? []).Select(e => e.Trim().TrimStart('.').ToLowerInvariant()).Where(e => e.Length > 0).Distinct().ToArray();

    private static (int Count, long Bytes) Count(string folder, IReadOnlyCollection<string> extensions, IReadOnlySet<string> biosFiles)
    {
        if (!Directory.Exists(folder))
        {
            return (0, 0);
        }

        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.System };
        var count = 0;
        long bytes = 0;
        foreach (var file in new DirectoryInfo(folder).EnumerateFiles("*", options))
        {
            bytes += file.Length;

            // macOS leaves ._ files next to every game
            if (!file.Name.StartsWith('.') && extensions.Contains(file.Extension.TrimStart('.'), StringComparer.OrdinalIgnoreCase) && !biosFiles.Contains(file.Name))
            {
                count++;
            }
        }

        return (count, bytes);
    }
}

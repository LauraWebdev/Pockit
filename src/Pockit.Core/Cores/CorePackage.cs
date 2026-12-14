using System.IO.Compression;
using Pockit.Core.Storage;

namespace Pockit.Core.Cores;

/// <summary>A file in a core ZIP</summary>
/// <param name="Path">The path on the card with forward slashes</param>
/// <param name="Exists">A file is already at the target path</param>
/// <param name="IsJunk">Not meant for the Pocket (Readme or junk files)</param>
/// <param name="TargetPath">Where the file is written relative to the root</param>
public sealed record PackageFile(string Path, long Size, bool Exists, bool IsJunk, string TargetPath)
{
    // Safe folders for cores to use
    private static readonly HashSet<string> PocketFolders = new(StringComparer.OrdinalIgnoreCase)
    {
        "Assets", "Cores", "GB Studio", "Memories", "Platforms", "Presets", "Saves", "Settings",
    };

    public bool IsPlatformFile => Path.StartsWith("Platforms/", StringComparison.OrdinalIgnoreCase);


    public bool IsOutsidePocketFolders
    {
        get
        {
            if (IsJunk)
            {
                return false;
            }

            var slash = Path.IndexOf('/');
            return slash < 0 || !PocketFolders.Contains(Path[..slash]);
        }
    }

    public bool SelectedByDefault => !IsJunk && !IsOutsidePocketFolders && !(IsPlatformFile && Exists);
}

/// <summary>
/// A core ZIP opened for installing
/// </summary>
public sealed class CorePackage : IDisposable
{
    private static readonly string[] RootFolders = ["Assets", "Cores", "Platforms", "Presets", "Settings", "Saves", "Input", "Interact"];

    private readonly ZipArchive _zip;
    private readonly Dictionary<string, ZipArchiveEntry> _entries;

    private CorePackage(ZipArchive zip, Dictionary<string, ZipArchiveEntry> entries, IReadOnlyList<PackageFile> files)
    {
        _zip = zip;
        _entries = entries;
        Files = files;
    }

    public IReadOnlyList<PackageFile> Files { get; }

    /// <summary>The ids of the cores, from <c>Cores/{id}/core.json</c></summary>
    public IReadOnlyList<string> CoreIds => Files
        .Select(f => f.Path.Split('/'))
        .Where(parts => parts.Length == 3 && parts[0].Equals("Cores", StringComparison.OrdinalIgnoreCase) && parts[2].Equals(CoreFiles.CoreJson, StringComparison.OrdinalIgnoreCase))
        .Select(parts => parts[1])
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .ToArray();

    /// <exception cref="InvalidDataException">The file isn't a ZIP</exception>
    /// <exception cref="IOException">The file can't be read</exception>
    public static CorePackage Open(string zipPath, PocketPaths paths) => Open(File.OpenRead(zipPath), paths);

    /// <param name="stream">The ZIP</param>
    /// <exception cref="InvalidDataException">The stream isn't a ZIP</exception>
    public static CorePackage Open(Stream stream, PocketPaths paths)
    {
        ZipArchive zip;
        try
        {
            zip = new ZipArchive(stream, ZipArchiveMode.Read);
        }
        catch
        {
            stream.Dispose();
            throw;
        }

        var fileEntries = zip.Entries.Where(e => !e.FullName.EndsWith('/') && !e.FullName.EndsWith('\\')).ToArray();
        var prefix = WrapperFolder(fileEntries.Select(e => Normalize(e.FullName)));

        var entries = new Dictionary<string, ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);
        var files = new List<PackageFile>();
        foreach (var entry in fileEntries)
        {
            var path = Normalize(entry.FullName);
            if (prefix.Length > 0 && path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                path = path[prefix.Length..];
            }

            string target;
            try
            {
                target = TargetPath(paths, path);
                paths.Resolve(target);
            }
            catch (ArgumentException)
            {
                continue;
            }

            if (!entries.TryAdd(path, entry))
            {
                continue;
            }

            files.Add(new PackageFile(path, entry.Length, File.Exists(paths.Resolve(target)), IsJunk(path), target));
        }

        return new CorePackage(zip, entries, files.OrderBy(f => f.Path, StringComparer.OrdinalIgnoreCase).ToArray());
    }

    /// <summary>Opens the content of a file</summary>
    /// <exception cref="KeyNotFoundException">The package has no file at <paramref name="path"/></exception>
    public Stream OpenFile(string path) => _entries[path].Open();

    public void Dispose() => _zip.Dispose();

    /// <summary>Platforms the user archived stay in <c>Platforms/_archive</c></summary>
    private static string TargetPath(PocketPaths paths, string path)
    {
        var parts = path.Split('/');
        if (parts.Length == 2 && parts[0].Equals("Platforms", StringComparison.OrdinalIgnoreCase) && parts[1].EndsWith(".json", StringComparison.OrdinalIgnoreCase))
        {
            var archived = $"Platforms/_archive/{parts[1]}";
            if (File.Exists(paths.Resolve(archived)))
            {
                return archived;
            }
        }

        return path;
    }

    private static string WrapperFolder(IEnumerable<string> paths)
    {
        var tops = paths.Where(p => !IsJunk(p)).Select(p => p.Split('/')).ToArray();
        if (tops.Length == 0 || tops.Any(parts => parts.Length < 2))
        {
            return string.Empty;
        }

        var first = tops[0][0];
        var shared = tops.All(parts => parts[0].Equals(first, StringComparison.OrdinalIgnoreCase));
        var wrapsCardFolders = tops.Any(parts => RootFolders.Contains(parts[1], StringComparer.OrdinalIgnoreCase));
        return shared && wrapsCardFolders && !RootFolders.Contains(first, StringComparer.OrdinalIgnoreCase) ? first + "/" : string.Empty;
    }

    private static bool IsJunk(string path)
    {
        var parts = path.Split('/');
        var name = parts[^1];
        return parts.Any(p => p.Equals("__MACOSX", StringComparison.OrdinalIgnoreCase))
               || name is ".DS_Store" or ".keep" or ".gitkeep"
               || name.EndsWith(".mra", StringComparison.OrdinalIgnoreCase)
               || (parts.Length == 1 && (name.EndsWith(".md", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".txt", StringComparison.OrdinalIgnoreCase)));
    }

    private static string Normalize(string path) => path.Replace('\\', '/').TrimStart('/');
}

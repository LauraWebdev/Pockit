using Pockit.Core.Storage;

namespace Pockit.Core.Palettes;

/// <summary>A palette file on the card</summary>
/// <param name="RelativePath">The path below the palettes folder</param>
/// <param name="Palette">The colors, or <see langword="null"/> when the file isn't a palette</param>
public sealed record PaletteFile(string RelativePath, GbPalette? Palette, DateTimeOffset ChangedAt)
{
    public string Name => PaletteLibrary.NameOf(RelativePath);

    public string Folder => PaletteLibrary.FolderOf(RelativePath);
}

/// <summary>The palettes in <c>Assets/gb/common/Palettes</c> and its subfolders</summary>
public sealed class PaletteLibrary(PocketPaths paths)
{
    public const string Extension = ".pal";

    public const string GbpExtension = ".gbp";

    public const string DefaultFolderName = "Palettes";

    public const int MaxNameLength = 100;

    /// <summary>Characters FAT32 and exFAT don't allow in names</summary>
    public const string InvalidNameCharacters = "/ \\ : * ? \" < > |";

    private static readonly char[] InvalidChars = ['/', '\\', ':', '*', '?', '"', '<', '>', '|'];

    public PocketPaths Paths { get; } = paths;

    /// <summary>The palettes folder</summary>
    public string FolderPath
    {
        get
        {
            var parent = Paths.PlatformAssets("gb");
            try
            {
                if (Directory.Exists(parent))
                {
                    var existing = Directory
                        .EnumerateDirectories(parent)
                        .FirstOrDefault(d => Path.GetFileName(d).Equals(DefaultFolderName, StringComparison.OrdinalIgnoreCase));
                    if (existing is not null)
                    {
                        return existing;
                    }
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
            }

            return Path.Combine(parent, DefaultFolderName);
        }
    }

    /// <summary>The folder for <see cref="PocketPaths.Relative"/></summary>
    public string RelativeFolderPath => Paths.Relative(FolderPath);

    /// <summary>Valid: not empty and without <see cref="InvalidNameCharacters"/></summary>
    public static bool IsValidName(string? name)
    {
        var trimmed = name?.Trim();
        return !string.IsNullOrEmpty(trimmed)
               && trimmed.Length <= MaxNameLength
               && trimmed is not ("." or "..")
               && trimmed.IndexOfAny(InvalidChars) < 0
               && !trimmed.Any(char.IsControl);
    }

    /// <summary>Valid: empty, or names joined with <c>/</c> not ending in a dot</summary>
    public static bool IsValidFolder(string? folder) => string.IsNullOrWhiteSpace(folder) || folder
        .Trim()
        .Trim('/')
        .Split('/')
        .All(part => IsValidName(part) && !part.Trim().EndsWith('.'));

    /// <summary>Eg: <c>Classic/Grays.pal</c></summary>
    /// <exception cref="ArgumentException">The name or folder isn't valid</exception>
    public static string PathOf(string? folder, string name)
    {
        if (!IsValidName(name) || !IsValidFolder(folder))
        {
            throw new ArgumentException($"'{folder}/{name}' can't be used as a palette path.", nameof(name));
        }

        var cleanFolder = string.Join('/', (folder ?? string.Empty).Trim().Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries).Select(f => f.Trim()));
        return (cleanFolder.Length == 0 ? string.Empty : cleanFolder + "/") + name.Trim() + Extension;
    }

    public static string NameOf(string relativePath) => Path.GetFileNameWithoutExtension(relativePath.Replace('\\', '/').Split('/')[^1]);

    public static string FolderOf(string relativePath)
    {
        var path = relativePath.Replace('\\', '/');
        var slash = path.LastIndexOf('/');
        return slash < 0 ? string.Empty : path[..slash];
    }

    /// <summary>The full path of a palette</summary>
    /// <exception cref="ArgumentException">The path leaves the palettes folder</exception>
    public string FullPath(string relativePath)
    {
        var folder = Path.GetFullPath(FolderPath);
        var full = Path.GetFullPath(Path.Combine(folder, relativePath.Replace('/', Path.DirectorySeparatorChar)));
        if (!full.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException($"'{relativePath}' is outside of the palettes folder.", nameof(relativePath));
        }

        return full;
    }

    public bool Exists(string relativePath) => File.Exists(FullPath(relativePath));

    /// <summary>Reads every <c>.pal</c> file, also in subfolders</summary>
    /// <exception cref="IOException">The card can't be read</exception>
    /// <exception cref="UnauthorizedAccessException">The card can't be read</exception>
    public async Task<IReadOnlyList<PaletteFile>> LoadAllAsync(CancellationToken cancellationToken = default)
    {
        var folder = FolderPath;
        if (!Directory.Exists(folder))
        {
            return [];
        }

        var files = new List<PaletteFile>();
        foreach (var path in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
        {
            // Skips dot files
            var name = Path.GetFileName(path);
            if (name.StartsWith('.') || !name.EndsWith(Extension, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            files.Add(await ReadAsync(folder, path, cancellationToken).ConfigureAwait(false));
        }

        return files;
    }

    /// <summary>The subfolders</summary>
    /// <exception cref="IOException">The card can't be read</exception>
    /// <exception cref="UnauthorizedAccessException">The card can't be read</exception>
    public IReadOnlyList<string> LoadFolders()
    {
        var folder = FolderPath;
        if (!Directory.Exists(folder))
        {
            return [];
        }

        return Directory.EnumerateDirectories(folder, "*", SearchOption.AllDirectories)
            .Select(d => Path.GetRelativePath(folder, d).Replace('\\', '/'))
            .Where(d => !d.Split('/').Any(part => part.StartsWith('.')))
            .ToArray();
    }

    /// <summary>Writes a palette</summary>
    /// <exception cref="IOException">The card can't be written</exception>
    /// <exception cref="UnauthorizedAccessException">The card can't be written</exception>
    public async Task<PaletteFile> SaveAsync(string relativePath, GbPalette palette, bool writeGbp, CancellationToken cancellationToken = default)
    {
        var full = FullPath(relativePath);
        await WriteAsync(full, palette.ToBytes(), cancellationToken).ConfigureAwait(false);
        if (writeGbp)
        {
            await WriteAsync(Path.ChangeExtension(full, GbpExtension), palette.ToGbpBytes(), cancellationToken).ConfigureAwait(false);
        }

        return new PaletteFile(relativePath, palette, File.GetLastWriteTimeUtc(full));
    }

    /// <summary>Renames or moves a palette</summary>
    /// <exception cref="IOException">The card can't be written, or the target exists</exception>
    /// <exception cref="UnauthorizedAccessException">The card can't be written</exception>
    public PaletteFile Move(PaletteFile file, string newRelativePath)
    {
        var from = FullPath(file.RelativePath);
        var to = FullPath(newRelativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(to)!);
        File.Move(from, to);

        var gbp = Path.ChangeExtension(from, GbpExtension);
        if (File.Exists(gbp))
        {
            File.Move(gbp, Path.ChangeExtension(to, GbpExtension), overwrite: true);
        }

        DeleteEmptyFolders(Path.GetDirectoryName(from)!);
        return file with { RelativePath = newRelativePath };
    }

    /// <summary>Deletes a palette</summary>
    /// <exception cref="IOException">The card can't be written</exception>
    /// <exception cref="UnauthorizedAccessException">The card can't be written</exception>
    public void Delete(string relativePath)
    {
        var full = FullPath(relativePath);
        File.Delete(full);
        File.Delete(Path.ChangeExtension(full, GbpExtension));
        DeleteEmptyFolders(Path.GetDirectoryName(full)!);
    }

    /// <summary>Returns an unused filename</summary>
    public string FreeName(string? folder, string name)
    {
        if (!Exists(PathOf(folder, name)))
        {
            return name;
        }

        for (var i = 2; ; i++)
        {
            var candidate = $"{name} {i}";
            if (!Exists(PathOf(folder, candidate)))
            {
                return candidate;
            }
        }
    }

    private static Task WriteAsync(string path, byte[] data, CancellationToken cancellationToken) =>
        SafeFile.WriteAsync(path, stream => stream.WriteAsync(data, cancellationToken).AsTask());

    private static async Task<PaletteFile> ReadAsync(string folder, string path, CancellationToken cancellationToken)
    {
        var relative = Path.GetRelativePath(folder, path).Replace('\\', '/');
        var changed = File.GetLastWriteTimeUtc(path);
        try
        {
            var info = new FileInfo(path);
            if (info.Length != GbPalette.FileLength)
            {
                return new PaletteFile(relative, null, changed);
            }

            var data = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
            return new PaletteFile(relative, GbPalette.Read(data), changed);
        }
        catch (InvalidDataException)
        {
            return new PaletteFile(relative, null, changed);
        }
    }

    private void DeleteEmptyFolders(string folder)
    {
        var root = Path.GetFullPath(FolderPath).TrimEnd(Path.DirectorySeparatorChar);
        var current = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar);
        try
        {
            while (current.Length > root.Length && current.StartsWith(root, StringComparison.OrdinalIgnoreCase)
                   && Directory.Exists(current) && !Directory.EnumerateFileSystemEntries(current).Any())
            {
                Directory.Delete(current);
                current = Path.GetDirectoryName(current)!;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Trace.TraceWarning($"Couldn't remove the empty folder {current}: {e.Message}");
        }
    }
}

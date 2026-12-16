using Pockit.Core.Storage;

namespace Pockit.Core.Saves;

/// <summary>A game's save in <c>Saves</c></summary>
/// <param name="RelativePath">The path after <c>Saves</c></param>
/// <param name="ChangedAt">When the file was last written</param>
public sealed record SaveFile(string Path, string RelativePath, DateTimeOffset ChangedAt, long Size)
{
    public string FileName => System.IO.Path.GetFileName(Path);

    public string Game => System.IO.Path.GetFileNameWithoutExtension(Path);

    // First folder determines the platform
    public string PlatformId => RelativePath.IndexOf('/') is var end and > 0 ? RelativePath[..end] : string.Empty;
}

/// <summary>The saves in <c>Saves</c></summary>
public sealed class SaveLibrary(PocketPaths paths)
{
    public const string Extension = ".sav";

    public PocketPaths Paths { get; } = paths;

    public string FolderPath => Paths.Saves;

    /// <summary>Finds every <c>.sav</c> in <c>Saves</c></summary>
    /// <exception cref="IOException">The card can't be read</exception>
    /// <exception cref="UnauthorizedAccessException">The card can't be read</exception>
    public IReadOnlyList<SaveFile> LoadAll()
    {
        if (!Directory.Exists(FolderPath))
        {
            return [];
        }

        return new DirectoryInfo(FolderPath)
            .EnumerateFiles("*" + Extension, SearchOption.AllDirectories)
            // Skip dot files, and names that just start with .sav
            .Where(file => !file.Name.StartsWith('.') && file.Extension.Equals(Extension, StringComparison.OrdinalIgnoreCase))
            .Select(Read)
            .ToList();
    }

    /// <returns>The save or <see langword="null"/> when the file is gone</returns>
    /// <exception cref="IOException">The card can't be read</exception>
    /// <exception cref="UnauthorizedAccessException">The card can't be read</exception>
    public SaveFile? Find(SaveFile save)
    {
        var file = new FileInfo(save.Path);
        return file.Exists ? Read(file) : null;
    }

    /// <exception cref="ArgumentException">The file isn't in the saves folder</exception>
    /// <exception cref="IOException">The card can't be written</exception>
    /// <exception cref="UnauthorizedAccessException">The card can't be written</exception>
    public void Delete(SaveFile save) => File.Delete(Check(save));

    /// <returns>The new file</returns>
    /// <exception cref="IOException">A file can't be read or written</exception>
    /// <exception cref="UnauthorizedAccessException">A file can't be read or written</exception>
    public string Export(SaveFile save, string folder)
    {
        var path = Path.Combine(folder, save.FileName);
        File.Copy(save.Path, path, overwrite: true);
        return path;
    }

    /// <returns>The save that is now on the card</returns>
    /// <exception cref="ArgumentException">The file isn't in the saves folder</exception>
    /// <exception cref="IOException">A file can't be read or written</exception>
    /// <exception cref="UnauthorizedAccessException">A file can't be read or written</exception>
    public async Task<SaveFile> ReplaceAsync(SaveFile save, string sourcePath, CancellationToken cancellationToken = default)
    {
        var path = Check(save);

        // The save stays as it is until the new one is fully on the card
        var temp = path + ".pockit-tmp";
        try
        {
            await using (var source = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, useAsync: true))
            {
                await new CardWriter().WriteAsync(source, temp, cancellationToken: cancellationToken).ConfigureAwait(false);
            }

            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            File.Delete(temp);
        }

        return Read(new FileInfo(path));
    }

    private SaveFile Read(FileInfo file) => new(
        file.FullName,
        Path.GetRelativePath(FolderPath, file.FullName).Replace('\\', '/'),
        new DateTimeOffset(file.LastWriteTimeUtc),
        file.Length);

    private string Check(SaveFile save)
    {
        var path = Path.GetFullPath(save.Path);
        var folder = Path.GetFullPath(FolderPath);
        if (!path.StartsWith(Path.EndsInDirectorySeparator(folder) ? folder : folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException($"{save.FileName} isn't in the saves folder.", nameof(save));
        }

        return path;
    }
}

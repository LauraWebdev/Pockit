using System.Globalization;

namespace Pockit.Core.Saves;

/// <summary>A copy of a save</summary>
/// <param name="BackedUpAt">Backup date</param>
/// <param name="ChangedAt">Creation/change date</param>
public sealed record SaveVersion(string Path, DateTimeOffset BackedUpAt, DateTimeOffset ChangedAt, long Size);

/// <summary>A save with its versions</summary>
/// <param name="Versions">Newest first sorted</param>
/// <param name="Current">The current version on the card, <see langword="null"/> when the save changed since the last backup</param>
public sealed record SaveBackupStatus(SaveFile Save, IReadOnlyList<SaveVersion> Versions, SaveVersion? Current)
{
    public bool IsBackedUp => Current is not null;
}

public sealed class SaveBackupStore(string folder)
{
    // In UTC
    public const string TimeFormat = "yyyyMMdd'T'HHmmss'Z'";

    public string Folder { get; } = folder;

    public string FolderOf(SaveFile save)
    {
        var root = Path.GetFullPath(Folder);
        var full = Path.GetFullPath(Path.Combine(root, save.RelativePath.Replace('/', Path.DirectorySeparatorChar)));
        if (!full.StartsWith(Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException($"'{save.RelativePath}' is outside of {Folder}.", nameof(save));
        }

        return full;
    }

    /// <summary>The versions of <paramref name="save"/></summary>
    /// <exception cref="IOException">The backup folder can't be read</exception>
    /// <exception cref="UnauthorizedAccessException">The backup folder can't be read</exception>
    public IReadOnlyList<SaveVersion> Versions(SaveFile save)
    {
        var folder = new DirectoryInfo(FolderOf(save));
        if (!folder.Exists)
        {
            return [];
        }

        var versions = new List<SaveVersion>();
        foreach (var file in folder.EnumerateFiles())
        {
            // Ignore other files
            if (DateTimeOffset.TryParseExact(Path.GetFileNameWithoutExtension(file.Name), TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var backedUpAt))
            {
                versions.Add(new SaveVersion(file.FullName, backedUpAt, new DateTimeOffset(file.LastWriteTimeUtc), file.Length));
            }
        }

        return versions.OrderByDescending(v => v.BackedUpAt).ToList();
    }

    /// <summary>Finds the version that is on the card</summary>
    /// <returns>The version, or <see langword="null"/> when the save isn't backed up</returns>
    /// <exception cref="IOException">A file can't be read</exception>
    /// <exception cref="UnauthorizedAccessException">A file can't be read</exception>
    public static async Task<SaveVersion?> FindCurrentAsync(SaveFile save, IReadOnlyList<SaveVersion> versions, CancellationToken cancellationToken = default)
    {
        byte[]? content = null;
        foreach (var version in versions.Where(v => v.Size == save.Size))
        {
            content ??= await File.ReadAllBytesAsync(save.Path, cancellationToken).ConfigureAwait(false);
            var stored = await File.ReadAllBytesAsync(version.Path, cancellationToken).ConfigureAwait(false);
            if (content.AsSpan().SequenceEqual(stored))
            {
                return version;
            }
        }

        return null;
    }

    /// <summary>Reads the versions of <paramref name="save"/> and whether its on the card</summary>
    /// <exception cref="IOException">A file can't be read</exception>
    /// <exception cref="UnauthorizedAccessException">A file can't be read</exception>
    public async Task<SaveBackupStatus> StatusAsync(SaveFile save, CancellationToken cancellationToken = default)
    {
        var versions = Versions(save);
        return new SaveBackupStatus(save, versions, await FindCurrentAsync(save, versions, cancellationToken).ConfigureAwait(false));
    }

    /// <summary>Stores <paramref name="save"/> as a version</summary>
    /// <param name="now">The backup time</param>
    /// <returns>The version with the save and whether its new</returns>
    /// <exception cref="IOException">A file can't be read or written</exception>
    /// <exception cref="UnauthorizedAccessException">A file can't be read or written</exception>
    public async Task<(SaveVersion Version, bool IsNew)> BackUpAsync(SaveFile save, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        var versions = Versions(save);
        if (await FindCurrentAsync(save, versions, cancellationToken).ConfigureAwait(false) is { } current)
        {
            return (current, false);
        }

        var folder = FolderOf(save);
        Directory.CreateDirectory(folder);

        var time = new DateTimeOffset(now.UtcDateTime.Ticks / TimeSpan.TicksPerSecond * TimeSpan.TicksPerSecond, TimeSpan.Zero);
        var path = Path.Combine(folder, time.ToString(TimeFormat, CultureInfo.InvariantCulture) + Path.GetExtension(save.Path));
        await using (var source = new FileStream(save.Path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, useAsync: true))
        await using (var target = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, useAsync: true))
        {
            await source.CopyToAsync(target, cancellationToken).ConfigureAwait(false);
        }

        File.SetLastWriteTimeUtc(path, save.ChangedAt.UtcDateTime);
        return (new SaveVersion(path, time, save.ChangedAt, save.Size), true);
    }

    /// <summary>Puts <paramref name="version"/> on the card</summary>
    /// <returns>The save</returns>
    /// <exception cref="ArgumentException">The save isn't in the saves folder</exception>
    /// <exception cref="IOException">A file can't be read or written</exception>
    /// <exception cref="UnauthorizedAccessException">A file can't be read or written</exception>
    public async Task<SaveFile> RestoreAsync(SaveLibrary library, SaveFile save, SaveVersion version, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        await BackUpAsync(save, now, cancellationToken).ConfigureAwait(false);
        return await library.ReplaceAsync(save, version.Path, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Copies <paramref name="version"/> into <paramref name="folder"/></summary>
    /// <param name="zone">The time zone for the time</param>
    /// <returns>The new file</returns>
    /// <exception cref="IOException">A file can't be read or written</exception>
    /// <exception cref="UnauthorizedAccessException">A file can't be read or written</exception>
    public static string Export(SaveFile save, SaveVersion version, string folder, TimeZoneInfo zone)
    {
        var time = TimeZoneInfo.ConvertTime(version.ChangedAt, zone).ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
        var path = Path.Combine(folder, $"{save.Game} ({time}){Path.GetExtension(save.Path)}");
        File.Copy(version.Path, path, overwrite: true);
        return path;
    }
}

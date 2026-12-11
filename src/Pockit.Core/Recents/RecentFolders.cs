using System.Text.Json;
using System.Text.Json.Serialization;

namespace Pockit.Core.Recents;

/// <summary>A folder that was opened before</summary>
public sealed record RecentFolder(string Path, DateTimeOffset LastOpened);

/// <summary>
/// The list of recently opened folders, newest first. Paths are compared case-insensitively on Windows and macOS
/// </summary>
public sealed class RecentFolderList
{
    public const int MaxCount = 25;

    private readonly List<RecentFolder> _items;

    public RecentFolderList(IEnumerable<RecentFolder>? items = null)
    {
        _items = [];
        foreach (var item in (items ?? []).OrderByDescending(i => i.LastOpened))
        {
            if (!TryNormalize(item.Path, out var path) || IndexOf(path) >= 0)
            {
                continue; // skip broken or duplicate
            }

            _items.Add(item with { Path = path });
        }

        Trim();
    }

    public static StringComparer PathComparer { get; } =
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    public IReadOnlyList<RecentFolder> Items => _items;

    /// <summary>Adds <paramref name="path"/> or moves it to the top with a new time</summary>
    public RecentFolder Touch(string path, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        var index = IndexOf(path);
        if (index >= 0)
        {
            _items.RemoveAt(index);
        }

        var entry = new RecentFolder(Normalize(path), now);
        _items.Insert(0, entry);
        Trim();
        return entry;
    }

    /// <summary>Removes <paramref name="path"/> from the list</summary>
    public bool Remove(string path)
    {
        var index = IndexOf(path);
        if (index < 0)
        {
            return false;
        }

        _items.RemoveAt(index);
        return true;
    }

    /// <summary>Full path without a trailing separator, except for roots like <c>E:\</c></summary>
    public static string Normalize(string path)
    {
        var full = Path.GetFullPath(path);
        return Path.GetPathRoot(full) == full ? full : Path.TrimEndingDirectorySeparator(full);
    }

    private static bool TryNormalize(string? path, out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        try
        {
            normalized = Normalize(path);
            return true;
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    private int IndexOf(string path)
    {
        var normalized = Normalize(path);
        return _items.FindIndex(i => PathComparer.Equals(i.Path, normalized));
    }

    private void Trim()
    {
        if (_items.Count > MaxCount)
        {
            _items.RemoveRange(MaxCount, _items.Count - MaxCount);
        }
    }
}

/// <summary>Reads and writes <see cref="RecentFolderList"/> as a JSON file</summary>
public sealed class RecentFolderStore(string filePath)
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public string FilePath { get; } = filePath;

    public async Task<RecentFolderList> LoadAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await using var stream = File.OpenRead(FilePath);
            var file = await JsonSerializer.DeserializeAsync<StoreFile>(stream, JsonOptions, cancellationToken).ConfigureAwait(false);
            return new RecentFolderList(file?.Folders?.Where(f => f is not null));
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException or JsonException or IOException or UnauthorizedAccessException)
        {
            return new RecentFolderList();
        }
    }

    public async Task SaveAsync(RecentFolderList list, CancellationToken cancellationToken = default)
    {
        var directory = Path.GetDirectoryName(FilePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        // First write as temp file so a failed save doesn't overwrite
        var tempPath = FilePath + ".tmp";
        await using (var stream = File.Create(tempPath))
        {
            await JsonSerializer.SerializeAsync(stream, new StoreFile(1, [.. list.Items]), JsonOptions, cancellationToken).ConfigureAwait(false);
        }

        File.Move(tempPath, FilePath, overwrite: true);
    }

    private sealed record StoreFile(
        [property: JsonPropertyName("version")] int Version,
        [property: JsonPropertyName("folders")] List<RecentFolder>? Folders);
}

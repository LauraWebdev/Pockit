using Pockit.Core.SaveStates;
using Pockit.Core.Saves;
using Pockit.Core.Screenshots;
using Pockit.Core.Storage;

namespace Pockit.Core.Camera;

/// <summary>A save with camera photos</summary>
/// <param name="Folder">The folder on the card</param>
/// <param name="PlatformId">Empty for a cartridge</param>
/// <param name="Cartridge">The platform name if it's the save of a cartridge Memory</param>
public sealed record CameraFile(string Path, string Game, string Folder, string PlatformId, string? Cartridge, DateTimeOffset ChangedAt, long Size)
{
    public string FileName => System.IO.Path.GetFileName(Path);
}

/// <summary>The photos of a game</summary>
public sealed record CameraRoll(string Game, IReadOnlyList<CameraPhoto> Photos);

/// <summary>The Game Boy Camera photos in Saves and Memories</summary>
public sealed class CameraLibrary(PocketPaths paths)
{
    public const int DisplayScale = 10;

    public PocketPaths Paths { get; } = paths;

    /// <summary>Reads the photos of every save</summary>
    /// <exception cref="IOException">The card can't be read</exception>
    /// <exception cref="UnauthorizedAccessException">The card can't be read</exception>
    public async Task<IReadOnlyList<CameraRoll>> LoadAllAsync(CancellationToken cancellationToken = default)
    {
        var seen = new HashSet<byte[]>(new SameShades());
        var rolls = new Dictionary<string, List<CameraPhoto>>(StringComparer.OrdinalIgnoreCase);

        // Deduplication between saves
        foreach (var file in Files().OrderByDescending(f => f.ChangedAt).ThenBy(f => f.Path, StringComparer.OrdinalIgnoreCase))
        {
            if (await ReadAsync(file, cancellationToken).ConfigureAwait(false) is not { } data)
            {
                continue;
            }

            if (!rolls.TryGetValue(file.Game, out var photos))
            {
                rolls[file.Game] = photos = [];
            }

            foreach (var (shades, kind) in CameraSave.Read(data))
            {
                if (seen.Add(shades))
                {
                    photos.Add(new CameraPhoto(0, shades, file, kind));
                }
            }
        }

        return rolls.Values.Where(photos => photos.Count > 0)
            .Select(photos => new CameraRoll(photos[0].File.Game, [.. photos.OrderBy(p => p.Kind).Select((p, i) => p with { Number = i + 1 })]))
            .OrderBy(roll => roll.Game, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public static (int Width, int Height) ExportSize(ScreenshotExportSize size)
    {
        var scale = size switch
        {
            ScreenshotExportSize.PocketDisplay => DisplayScale,
            ScreenshotExportSize.Double => 2,
            ScreenshotExportSize.Triple => 3,
            ScreenshotExportSize.Quadruple => 4,
            ScreenshotExportSize.Decuple => 10,
            _ => 1,
        };
        return (CameraPhoto.Width * scale, CameraPhoto.Height * scale);
    }

    public static string ExportFileName(CameraRoll roll, CameraPhoto photo) => $"{ScreenshotLibrary.ExportName(roll.Game)}_{photo.Number:00}.png";

    private IEnumerable<CameraFile> Files()
    {
        foreach (var save in new SaveLibrary(Paths).LoadAll())
        {
            yield return new CameraFile(save.Path, save.Game, Folder(save.Path), save.PlatformId, null, save.ChangedAt, save.Size);
        }

        var memories = new DirectoryInfo(Paths.SaveStates);
        if (!memories.Exists)
        {
            yield break;
        }

        foreach (var file in memories.EnumerateFiles("*" + SaveLibrary.Extension).Where(file => !file.Name.StartsWith('.') && file.Extension.Equals(SaveLibrary.Extension, StringComparison.OrdinalIgnoreCase)))
        {
            var name = SaveStateName.Parse(file.Name);
            yield return new CameraFile(file.FullName, name?.Title ?? Path.GetFileNameWithoutExtension(file.Name), Folder(file.FullName), string.Empty,
                SaveStateLibrary.Cartridge(name?.SystemCode).Platform, new DateTimeOffset(file.LastWriteTimeUtc), file.Length);
        }
    }

    private string Folder(string path) => Path.GetRelativePath(Paths.Root, Path.GetDirectoryName(path)!).Replace('\\', '/');

    /// <returns><see langword="null"/> if it isn't a camera save</returns>
    private static async Task<byte[]?> ReadAsync(CameraFile file, CancellationToken cancellationToken)
    {
        if (file.Size < CameraSave.Length || (!CameraSave.IsNamed(file.Game) && !await HasAlbumAsync(file.Path, cancellationToken).ConfigureAwait(false)))
        {
            return null;
        }

        var data = await File.ReadAllBytesAsync(file.Path, cancellationToken).ConfigureAwait(false);
        return data.Length >= CameraSave.Length ? data : null;
    }

    private static async Task<bool> HasAlbumAsync(string path, CancellationToken cancellationToken)
    {
        using var handle = File.OpenHandle(path, options: FileOptions.Asynchronous);
        var end = new byte[CameraSave.AlbumEndLength];
        var read = await RandomAccess.ReadAsync(handle, end, CameraSave.AlbumEnd, cancellationToken).ConfigureAwait(false);
        return read == end.Length && CameraSave.IsAlbumEnd(end);
    }

    private sealed class SameShades : IEqualityComparer<byte[]>
    {
        public bool Equals(byte[]? x, byte[]? y) => x.AsSpan().SequenceEqual(y);

        public int GetHashCode(byte[] shades)
        {
            var hash = new HashCode();
            hash.AddBytes(shades);
            return hash.ToHashCode();
        }
    }
}

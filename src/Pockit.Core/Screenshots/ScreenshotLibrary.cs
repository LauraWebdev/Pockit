using Pockit.Core.Cores;
using Pockit.Core.Storage;

namespace Pockit.Core.Screenshots;

/// <summary>The sizes screenshots can be exported at</summary>
public enum ScreenshotExportSize
{
    Original,
    PocketDisplay,
    Double,
    Triple,
    Quadruple,
    Decuple,
}

/// <summary>The screenshots in <c>Memories/Screenshots</c></summary>
public sealed class ScreenshotLibrary(PocketPaths paths)
{
    /// <summary>The Pocket's screen</summary>
    public const int ScreenWidth = 1600;
    public const int ScreenHeight = 1440;

    public const int FallbackScale = 10;

    public const int MaxExportGameLength = 60;

    private static readonly char[] InvalidNameChars = ['/', '\\', ':', '*', '?', '"', '<', '>', '|'];

    // The Pocket adds metadata in the PNG, this sequence is used to check for the actual end of the screenshot
    private static readonly byte[] PngEnd = [0x49, 0x45, 0x4E, 0x44, 0xAE, 0x42, 0x60, 0x82];

    public PocketPaths Paths { get; } = paths;

    public string FolderPath => Paths.Screenshots;

    /// <summary>Reads the screenshots</summary>
    /// <exception cref="IOException">The card can't be read</exception>
    /// <exception cref="UnauthorizedAccessException">The card can't be read</exception>
    public async Task<IReadOnlyList<Screenshot>> LoadAllAsync(CancellationToken cancellationToken = default)
    {
        if (!Directory.Exists(FolderPath))
        {
            return [];
        }

        var modes = new Dictionary<string, IReadOnlyList<ScalerMode>>(StringComparer.OrdinalIgnoreCase);
        var screenshots = new List<Screenshot>();
        foreach (var file in new DirectoryInfo(FolderPath).EnumerateFiles())
        {
            // Skips dot files
            if (file.Name.StartsWith('.') || !file.Extension.Equals(".png", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var screenshot = await ReadAsync(file, cancellationToken).ConfigureAwait(false);
            var coreModes = screenshot.Metadata.CoreId is { } coreId ? await ModesAsync(coreId, modes, cancellationToken).ConfigureAwait(false) : [];
            var (width, height) = DisplaySize(screenshot.Width, screenshot.Height, coreModes);
            screenshots.Add(screenshot with { DisplayWidth = width, DisplayHeight = height });
        }

        return screenshots;
    }

    public static (int Width, int Height) DisplaySize(int width, int height, IEnumerable<ScalerMode> modes)
    {
        var mode = modes.FirstOrDefault(m => m.Width == width && m.Height == height);
        if (mode is null)
        {
            return (width * FallbackScale, height * FallbackScale);
        }

        return mode.AspectHeight > mode.AspectWidth
            ? ((int)Math.Round((double)ScreenHeight * mode.AspectWidth / mode.AspectHeight), ScreenHeight)
            : (ScreenWidth, (int)Math.Round((double)ScreenWidth * mode.AspectHeight / mode.AspectWidth));
    }

    public static (int Width, int Height) ExportSize(Screenshot screenshot, ScreenshotExportSize size) => size switch
    {
        ScreenshotExportSize.PocketDisplay => (screenshot.DisplayWidth, screenshot.DisplayHeight),
        ScreenshotExportSize.Double => (screenshot.Width * 2, screenshot.Height * 2),
        ScreenshotExportSize.Triple => (screenshot.Width * 3, screenshot.Height * 3),
        ScreenshotExportSize.Quadruple => (screenshot.Width * 4, screenshot.Height * 4),
        ScreenshotExportSize.Decuple => (screenshot.Width * 10, screenshot.Height * 10),
        _ => (screenshot.Width, screenshot.Height),
    };

    public static string ExportFileName(Screenshot screenshot)
    {
        var game = ExportName(screenshot.Metadata.GameName);
        return game.Length > 0 ? game + "_" + screenshot.FileName : screenshot.FileName;
    }

    public static string ExportName(string game)
    {
        var name = string.Concat(game
            .Where(c => !char.IsControl(c) && Array.IndexOf(InvalidNameChars, c) < 0)
            .Select(c => c == ' ' ? '_' : char.ToLowerInvariant(c)));
        return name.Length > MaxExportGameLength ? name[..MaxExportGameLength] : name;
    }

    /// <summary>Deletes a <paramref name="screenshot"/></summary>
    /// <exception cref="ArgumentException">The file isn't in the screenshots folder</exception>
    /// <exception cref="IOException">The card can't be written</exception>
    /// <exception cref="UnauthorizedAccessException">The card can't be written</exception>
    public void Delete(Screenshot screenshot)
    {
        var path = Path.GetFullPath(screenshot.Path);
        if (!string.Equals(Path.GetDirectoryName(path), Path.GetFullPath(FolderPath), StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException($"{screenshot.FileName} isn't in the screenshots folder.", nameof(screenshot));
        }

        File.Delete(path);
    }

    private static async Task<Screenshot> ReadAsync(FileInfo file, CancellationToken cancellationToken)
    {
        using var handle = File.OpenHandle(file.FullName, options: FileOptions.Asynchronous);
        var length = RandomAccess.GetLength(handle);

        var header = new byte[24];
        var read = await RandomAccess.ReadAsync(handle, header, 0, cancellationToken).ConfigureAwait(false);
        var (width, height) = Screenshot.ReadSize(header.AsSpan(0, read));

        var metadata = ScreenshotMetadata.Empty;
        if (width > 0 && length >= header.Length + ScreenshotMetadata.Length)
        {
            var block = new byte[ScreenshotMetadata.Length];
            read = await RandomAccess.ReadAsync(handle, block, length - block.Length, cancellationToken).ConfigureAwait(false);
            if (read == block.Length && !block.AsSpan(block.Length - PngEnd.Length).SequenceEqual(PngEnd))
            {
                metadata = ScreenshotMetadata.Read(block);
            }
        }

        return new Screenshot(file.FullName, new DateTimeOffset(file.LastWriteTimeUtc), length, width, height, width, height, metadata);
    }

    private async Task<IReadOnlyList<ScalerMode>> ModesAsync(
        string coreId,
        Dictionary<string, IReadOnlyList<ScalerMode>> cache,
        CancellationToken cancellationToken)
    {
        if (cache.TryGetValue(coreId, out var modes))
        {
            return modes;
        }

        try
        {
            modes = await ScalerMode.LoadAsync(Paths, coreId, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception e) when (e is InvalidDataException or ArgumentException)
        {
            // Unknown or broken core: the fallback scale
            modes = [];
        }

        cache[coreId] = modes;
        return modes;
    }
}

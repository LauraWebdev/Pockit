using Pockit.Core.Storage;

namespace Pockit.Core.Screenshots;

/// <summary>The screenshots in <c>Memories/Screenshots</c></summary>
public sealed class ScreenshotLibrary(PocketPaths paths)
{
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

        var screenshots = new List<Screenshot>();
        foreach (var file in new DirectoryInfo(FolderPath).EnumerateFiles())
        {
            // Skips dot files
            if (file.Name.StartsWith('.') || !file.Extension.Equals(".png", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            screenshots.Add(await ReadAsync(file, cancellationToken).ConfigureAwait(false));
        }

        return screenshots;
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
}

using Pockit.Core.Cores;
using Pockit.Core.Storage;
using Pockit.Core.Text;

namespace Pockit.Core.SaveStates;

public enum SaveStateImport
{
    Imported,
    AlreadyOnCard,
    NotASaveState,
    NoSlotLeft,
}

/// <summary>The save states in <c>Memories/Save States</c></summary>
public sealed class SaveStateLibrary(PocketPaths paths)
{
    public PocketPaths Paths { get; } = paths;

    public string FolderPath => Paths.SaveStates;

    /// <summary>Reads the save states</summary>
    /// <exception cref="IOException">The card can't be read</exception>
    /// <exception cref="UnauthorizedAccessException">The card can't be read</exception>
    public async Task<IReadOnlyList<SaveState>> LoadAllAsync(CancellationToken cancellationToken = default)
    {
        var root = new DirectoryInfo(FolderPath);
        if (!root.Exists)
        {
            return [];
        }

        var states = new List<SaveState>();
        foreach (var file in StateFiles(root))
        {
            states.Add(await ReadAsync(file, null, null, cancellationToken).ConfigureAwait(false));
        }

        foreach (var folder in root.EnumerateDirectories().Where(f => !f.Name.StartsWith('.')))
        {
            var aspect = await CoreAspectAsync(folder.Name, cancellationToken).ConfigureAwait(false);
            foreach (var file in StateFiles(folder))
            {
                states.Add(await ReadAsync(file, folder.Name, aspect, cancellationToken).ConfigureAwait(false));
            }
        }

        return states;
    }

    /// <summary>Reads the picture of <paramref name="state"/></summary>
    /// <returns>The pixels or <see langword="null"/> when the file has no picture</returns>
    /// <exception cref="IOException">The card can't be read</exception>
    /// <exception cref="UnauthorizedAccessException">The card can't be read</exception>
    public static async Task<byte[]?> ReadPictureAsync(SaveState state, CancellationToken cancellationToken = default)
    {
        if (!state.HasPicture)
        {
            return null;
        }

        using var handle = File.OpenHandle(state.Path, options: FileOptions.Asynchronous);
        var data = new byte[SaveStatePicture.Length];
        var read = await RandomAccess.ReadAsync(handle, data, RandomAccess.GetLength(handle) - data.Length, cancellationToken).ConfigureAwait(false);
        return read == data.Length ? SaveStatePicture.Decode(data) : null;
    }

    /// <summary>The state's file, and the cartridge save next to it</summary>
    public static IReadOnlyList<string> FilesOf(SaveState state) => state.IsCartridge && File.Exists(state.SavePath) ? [state.Path, state.SavePath] : [state.Path];

    /// <exception cref="ArgumentException">The file isn't in the save states folder</exception>
    /// <exception cref="IOException">The card can't be written</exception>
    /// <exception cref="UnauthorizedAccessException">The card can't be written</exception>
    public void Delete(SaveState state)
    {
        var folder = Path.GetDirectoryName(Path.GetFullPath(state.Path));
        var root = Path.GetFullPath(FolderPath);
        var expected = state.CoreId is { } coreId ? Path.Combine(root, coreId) : root;
        if (!string.Equals(folder, expected, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException($"{state.FileName} isn't in the save states folder.", nameof(state));
        }

        foreach (var file in FilesOf(state))
        {
            File.Delete(file);
        }
    }

    /// <exception cref="IOException">A file can't be read or written</exception>
    /// <exception cref="UnauthorizedAccessException">A file can't be read or written</exception>
    public static void Export(SaveState state, string folder)
    {
        foreach (var file in FilesOf(state))
        {
            File.Copy(file, Path.Combine(folder, Path.GetFileName(file)), overwrite: true);
        }
    }

    /// <exception cref="IOException">A file can't be read or written</exception>
    /// <exception cref="UnauthorizedAccessException">A file can't be read or written</exception>
    public async Task<SaveStateImport> ImportAsync(string sourcePath, CancellationToken cancellationToken = default)
    {
        if (!Path.GetExtension(sourcePath).Equals(SaveState.Extension, StringComparison.OrdinalIgnoreCase) || await ReadHeaderAsync(sourcePath, null, cancellationToken).ConfigureAwait(false) is not { } header)
        {
            return SaveStateImport.NotASaveState;
        }

        // Cartridge saves have a different file location
        string folder;
        if (header.IsCartridge)
        {
            folder = FolderPath;
        }
        else if (header.CoreId is { } coreId && coreId.IndexOfAny(Path.GetInvalidFileNameChars()) < 0)
        {
            folder = Path.Combine(FolderPath, coreId);
        }
        else
        {
            return SaveStateImport.NotASaveState;
        }

        var target = Path.Combine(folder, Path.GetFileName(sourcePath));
        if (File.Exists(target))
        {
            return SaveStateImport.AlreadyOnCard;
        }

        if (Directory.Exists(folder) && StateFiles(new DirectoryInfo(folder)).Count() >= SaveState.SlotLimit)
        {
            return SaveStateImport.NoSlotLeft;
        }

        Directory.CreateDirectory(folder);
        var save = Path.ChangeExtension(sourcePath, ".sav");
        if (header.IsCartridge && File.Exists(save))
        {
            await CopyToCardAsync(save, Path.ChangeExtension(target, ".sav"), cancellationToken).ConfigureAwait(false);
        }

        await CopyToCardAsync(sourcePath, target, cancellationToken).ConfigureAwait(false);
        return SaveStateImport.Imported;
    }

    private static IEnumerable<FileInfo> StateFiles(DirectoryInfo folder) => folder.EnumerateFiles()
        // Skip dot files
        .Where(file => !file.Name.StartsWith('.') && file.Extension.Equals(SaveState.Extension, StringComparison.OrdinalIgnoreCase));

    private static async Task CopyToCardAsync(string sourcePath, string targetPath, CancellationToken cancellationToken)
    {
        try
        {
            await using var source = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, useAsync: true);
            await new CardWriter().WriteAsync(source, targetPath, cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            File.Delete(targetPath);
            throw;
        }

        File.SetLastWriteTimeUtc(targetPath, File.GetLastWriteTimeUtc(sourcePath));
    }

    private static async Task<SaveStateHeader?> ReadHeaderAsync(string path, bool? isCartridge, CancellationToken cancellationToken)
    {
        using var handle = File.OpenHandle(path, options: FileOptions.Asynchronous);
        var bytes = new byte[SaveStateHeader.Length];
        var read = await RandomAccess.ReadAsync(handle, bytes, 0, cancellationToken).ConfigureAwait(false);
        return SaveStateHeader.Read(bytes.AsSpan(0, read), isCartridge);
    }

    private static async Task<SaveState> ReadAsync(FileInfo file, string? coreId, (int Width, int Height)? coreAspect, CancellationToken cancellationToken)
    {
        var header = await ReadHeaderAsync(file.FullName, coreId is null, cancellationToken).ConfigureAwait(false);
        var name = SaveStateName.Parse(file.Name);
        var hasPicture = header is not null && file.Length >= SaveStateHeader.Length + SaveStatePicture.Length;
        var title = name?.Title ?? Path.GetFileNameWithoutExtension(file.Name);
        var savedAt = new DateTimeOffset(file.LastWriteTimeUtc);

        if (coreId is null)
        {
            var (platform, width, height) = Cartridge(name?.SystemCode);
            return new SaveState(file.FullName, savedAt, file.Length, header?.Game is { Length: > 0 } game ? game : title,
                null, null, platform, width, height, hasPicture);
        }

        var aspect = coreAspect ?? PlatformAspect(header?.PlatformId);
        return new SaveState(
            file.FullName, savedAt, file.Length,
            PocketText.GameName(header?.Game ?? string.Empty) is { Length: > 0 } coreGame ? coreGame : title,
            coreId,
            header?.Version is { Length: > 0 } version ? version : null,
            header?.Platform is { Length: > 0 } named ? named : header?.PlatformId ?? string.Empty,
            aspect.Width, aspect.Height, hasPicture);
    }

    private static (string Platform, int Width, int Height) Cartridge(string? system) => system?.ToUpperInvariant() switch
    {
        "GB" => ("Game Boy", 10, 9),
        "GBC" => ("Game Boy Color", 10, 9),
        "GBA" => ("Game Boy Advance", 3, 2),
        null or "USR" => (string.Empty, 10, 9),
        var other => (other, 10, 9),
    };

    private static (int Width, int Height) PlatformAspect(string? platformId) => platformId?.ToLowerInvariant() switch
    {
        "gb" or "gbc" => (10, 9),
        "gba" => (3, 2),
        _ => (4, 3),
    };

    /// <summary>The screen aspect ratio or <see langword="null"/> when the core isn't on the card</summary>
    private async Task<(int Width, int Height)?> CoreAspectAsync(string coreId, CancellationToken cancellationToken)
    {
        try
        {
            var modes = await ScalerMode.LoadAsync(Paths, coreId, cancellationToken).ConfigureAwait(false);
            return modes.FirstOrDefault() switch
            {
                null => null,
                { Rotation: 90 or 270 } turned => (turned.AspectHeight, turned.AspectWidth),
                var mode => (mode.AspectWidth, mode.AspectHeight),
            };
        }
        catch (Exception e) when (e is InvalidDataException or ArgumentException or FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
    }
}

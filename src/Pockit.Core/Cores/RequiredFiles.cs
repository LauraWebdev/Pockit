using Pockit.Core.Json;
using Pockit.Core.Storage;

namespace Pockit.Core.Cores;

/// <summary>A file required by the core in <c>Assets</c></summary>
/// <param name="FileName">The file name, eg: <c>bios.rom</c></param>
/// <param name="Folder">The folder relative to the root, eg: <c>Assets/gba/common</c></param>
/// <param name="AlternateFileNames">Other names the core accepts instead</param>
/// <param name="Required">The core doesn't start without it</param>
/// <param name="IsPresent">The file or one of its alternatives exists</param>
public sealed record RequiredFile(string FileName, string Folder, IReadOnlyList<string> AlternateFileNames, bool Required, string? Md5, bool IsPresent)
{
    public string RelativePath => $"{Folder}/{FileName}";
}

/// <summary>Finds the files a core needs in <c>Assets</c> from its <c>data.json</c></summary>
public static class RequiredFiles
{
    // Cores that ship example instance JSONs for games
    private static readonly HashSet<string> SkipInstanceFiles = new(StringComparer.OrdinalIgnoreCase)
    {
        "Mazamars312.NeoGeo",
        "Mazamars312.NeoGeo_Overdrive",
        "Mazamars312.NeoGeo_Analogizer",
        "Mazamars312.PC Engine CD",
        "obsidian.Vectrex",
    };

    private static readonly string[] CreatedByCore = [".sav", ".cfg"];

    /// <summary>Lists the files of an installed core</summary>
    /// <exception cref="InvalidDataException"><c>core.json</c> or <c>data.json</c> isn't valid</exception>
    /// <exception cref="FileNotFoundException">The core has no <c>core.json</c></exception>
    /// <exception cref="IOException">The card can't be read</exception>
    /// <exception cref="UnauthorizedAccessException">The card can't be read</exception>
    public static async Task<IReadOnlyList<RequiredFile>> FindAsync(PocketPaths paths, string coreId, CancellationToken cancellationToken = default)
    {
        var coreFolder = paths.Core(coreId);
        var (metadata, _) = await CoreFiles.ReadCoreJsonAsync(coreFolder, cancellationToken).ConfigureAwait(false);
        var platforms = metadata.PlatformIds ?? [];
        if (platforms.Count == 0)
        {
            return [];
        }

        var slots = await CoreFiles.ReadDataSlotsAsync(coreFolder, cancellationToken).ConfigureAwait(false);
        var files = new List<RequiredFile>();

        foreach (var slot in slots.Where(s => !s.Nonvolatile && !string.IsNullOrWhiteSpace(s.Filename)))
        {
            var folder = AssetFolder(paths, platforms, coreId, slot.Parameters, null);
            if (folder is not null)
            {
                files.Add(Check(paths, folder, slot.Filename!, slot.AlternateFilenames ?? [], slot.Required, slot.Md5));
            }
        }


        if (slots.FirstOrDefault()?.Parameters is { InstanceJson: true, CoreSpecific: true } instanceSlot
            && instanceSlot.PlatformIndex < platforms.Count
            && !SkipInstanceFiles.Contains(coreId))
        {
            foreach (var instance in FindInstanceFiles(paths.PlatformAssets(platforms[instanceSlot.PlatformIndex], coreId)))
            {
                cancellationToken.ThrowIfCancellationRequested();
                files.AddRange(await ReadInstanceAsync(paths, instance, platforms, coreId, slots, cancellationToken).ConfigureAwait(false));
            }
        }

        return files
            .Where(file => !CreatedByCore.Any(ext => file.FileName.EndsWith(ext, StringComparison.OrdinalIgnoreCase)))
            .DistinctBy(file => file.RelativePath, StringComparer.OrdinalIgnoreCase)
            .OrderBy(file => file.Folder, StringComparer.OrdinalIgnoreCase)
            .ThenBy(file => file.FileName, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static IEnumerable<string> FindInstanceFiles(string folder)
    {
        if (!Directory.Exists(folder))
        {
            return [];
        }

        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.System };
        return Directory.EnumerateFiles(folder, "*.json", options)
            .Where(file => !Path.GetRelativePath(folder, file)
                .Split(Path.DirectorySeparatorChar)
                .Any(part => part.StartsWith('.') || part.StartsWith("_alternatives", StringComparison.OrdinalIgnoreCase)))
            .Order(StringComparer.Ordinal);
    }

    private static async Task<IEnumerable<RequiredFile>> ReadInstanceAsync(PocketPaths paths, string path, IReadOnlyList<string> platforms, string coreId, IReadOnlyList<DataSlot> coreSlots, CancellationToken cancellationToken)
    {
        InstanceFile? file;
        try
        {
            file = await PocketJson.ReadFileAsync<InstanceFile>(path, cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidDataException e)
        {
            System.Diagnostics.Trace.TraceWarning(e.Message);
            return [];
        }

        if (file?.Instance?.DataSlots is not { } instanceSlots)
        {
            return [];
        }

        var result = new List<RequiredFile>();
        foreach (var instanceSlot in instanceSlots.Where(s => !string.IsNullOrWhiteSpace(s.Filename)))
        {
            var coreSlot = coreSlots.FirstOrDefault(s => s.Id == instanceSlot.Id);
            if (coreSlot is null || coreSlot.Nonvolatile)
            {
                continue;
            }

            var folder = AssetFolder(paths, platforms, coreId, coreSlot.Parameters, file.Instance.DataPath);
            if (folder is not null)
            {
                result.Add(Check(paths, folder, instanceSlot.Filename!, [], coreSlot.Required, instanceSlot.Md5));
            }
        }

        return result;
    }

    /// <returns>The folder relative to the root, or <see langword="null"/> when the slot names a platform the core doesn't have</returns>
    private static string? AssetFolder(PocketPaths paths, IReadOnlyList<string> platforms, string coreId, SlotParameters parameters, string? dataPath)
    {
        if (parameters.PlatformIndex >= platforms.Count)
        {
            return null;
        }

        var folder = $"Assets/{platforms[parameters.PlatformIndex]}/{(parameters.CoreSpecific ? coreId : PocketPaths.CommonFolder)}";
        if (!string.IsNullOrWhiteSpace(dataPath))
        {
            folder += "/" + dataPath.Trim('/', '\\').Replace('\\', '/');
        }

        try
        {
            paths.Resolve(folder);
            return folder;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    private static RequiredFile Check(PocketPaths paths, string folder, string fileName, IReadOnlyList<string> alternates, bool required, string? md5)
    {
        var present = alternates.Prepend(fileName).Any(name =>
        {
            try
            {
                return File.Exists(paths.Resolve($"{folder}/{name}"));
            }
            catch (ArgumentException)
            {
                return false;
            }
        });

        return new RequiredFile(fileName, folder, alternates, required, md5, present);
    }

    private sealed record InstanceFile(InstanceContent? Instance);

    private sealed record InstanceContent(string? DataPath, IReadOnlyList<InstanceSlot>? DataSlots);

    private sealed record InstanceSlot(
        [property: System.Text.Json.Serialization.JsonConverter(typeof(PocketNumberConverter))] long Id,
        string? Filename,
        string? Md5
    );
}

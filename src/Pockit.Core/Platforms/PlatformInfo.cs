using System.Text.Json;
using System.Text.Json.Nodes;
using Pockit.Core.Json;
using Pockit.Core.Storage;

namespace Pockit.Core.Platforms;

/// <summary>A platform that cores play, eg: <c>snes</c></summary>
/// <param name="Id">The lowercase id, eg: <c>snes</c></param>
/// <param name="IsArchived">The file is in <c>Platforms/_archive</c>, so the Analogue Pocket hides it</param>
public sealed record PlatformInfo(string Id, string? Name, string? Category, string? Manufacturer, int? Year, bool IsArchived = false)
{
    /// <summary>Character limit for name, category and manufacturer</summary>
    public const int MaxTextLength = 31;

    public string DisplayName => string.IsNullOrWhiteSpace(Name) ? Id : Name;

    public static bool FitsTextLimit(string? value) => (value?.Trim().Length ?? 0) <= MaxTextLength;

    /// <summary>Reads <c>Platforms/{id}.json</c>, or <c>Platforms/_archive/{id}.json</c> when archived</summary>
    /// <returns>The platform, or <see langword="null"/></returns>
    public static async Task<PlatformInfo?> LoadAsync(PocketPaths paths, string id, CancellationToken cancellationToken = default)
    {
        foreach (var (path, archived) in new[] { (paths.Platform(id), false), (paths.ArchivedPlatform(id), true) })
        {
            try
            {
                var file = await PocketJson.ReadFileAsync<PlatformFile>(path, cancellationToken).ConfigureAwait(false);
                if (file?.Platform is { } platform)
                {
                    return new PlatformInfo(id, platform.Name, platform.Category, platform.Manufacturer, platform.Year, archived);
                }
            }
            catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException)
            {
                System.Diagnostics.Trace.TraceWarning($"Platform {id} can't be read: {e.Message}");
            }
        }

        return null;
    }

    /// <summary>Reads every platform in <c>Platforms</c> and <c>Platforms/_archive</c>, sorted by id</summary>
    /// <exception cref="IOException">The card can't be read</exception>
    /// <exception cref="UnauthorizedAccessException">The card can't be read</exception>
    public static async Task<IReadOnlyList<PlatformInfo>> LoadAllAsync(PocketPaths paths, CancellationToken cancellationToken = default)
    {
        var ids = new[] { paths.Platforms, paths.ArchivedPlatforms }
            .Where(Directory.Exists)
            .SelectMany(folder => Directory.EnumerateFiles(folder, "*.json"))
            .Select(Path.GetFileNameWithoutExtension)
            .OfType<string>()
            .Where(id => !id.StartsWith('.'))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var platforms = new List<PlatformInfo>(ids.Length);
        foreach (var id in ids)
        {
            // A file that can't be read still shows, by its id
            platforms.Add(await LoadAsync(paths, id, cancellationToken).ConfigureAwait(false) ?? new PlatformInfo(id, null, null, null, null, !File.Exists(paths.Platform(id))));
        }

        return platforms;
    }

    /// <summary>Reads <c>{"platform": {}}</c> from a stream, eg: a data pack</summary>
    /// <returns>The platform, or <see langword="null"/> when the JSON has no <c>platform</c></returns>
    /// <exception cref="InvalidDataException">The JSON isn't valid</exception>
    public static async Task<PlatformInfo?> ReadAsync(Stream stream, string id, CancellationToken cancellationToken = default)
    {
        try
        {
            var file = await JsonSerializer.DeserializeAsync<PlatformFile>(stream, PocketJson.Options, cancellationToken).ConfigureAwait(false);
            return file?.Platform is { } platform ? new PlatformInfo(id, platform.Name, platform.Category, platform.Manufacturer, platform.Year) : null;
        }
        catch (JsonException e)
        {
            throw new InvalidDataException($"The platform {id} is not valid: {e.Message}", e);
        }
    }

    /// <summary>Writes name, category, manufacturer and year to the platform file.</summary>
    /// <exception cref="InvalidDataException">The existing file isn't valid JSON</exception>
    /// <exception cref="IOException">The file can't be written</exception>
    /// <exception cref="UnauthorizedAccessException">The file can't be written</exception>
    public async Task SaveAsync(PocketPaths paths, CancellationToken cancellationToken = default)
    {
        var path = IsArchived ? paths.ArchivedPlatform(Id) : paths.Platform(Id);
        var root = await PocketJson.ReadNodeAsync(path, cancellationToken).ConfigureAwait(false) as JsonObject ?? new JsonObject();
        if (root["platform"] is not JsonObject platform)
        {
            platform = new JsonObject();
            root["platform"] = platform;
        }

        Set(platform, "category", Category);
        Set(platform, "name", Name);
        Set(platform, "manufacturer", Manufacturer);
        if (Year is { } year)
        {
            platform["year"] = year;
        }
        else
        {
            platform.Remove("year");
        }

        await PocketJson.WriteFileAsync(path, root, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Moves the file between <c>Platforms</c> and <c>Platforms/_archive</c></summary>
    /// <returns>The platform at its new place</returns>
    /// <exception cref="IOException">The file can't be moved</exception>
    /// <exception cref="UnauthorizedAccessException">The file can't be moved</exception>
    public PlatformInfo MoveTo(PocketPaths paths, bool archived)
    {
        if (archived == IsArchived)
        {
            return this;
        }

        var target = archived ? paths.ArchivedPlatform(Id) : paths.Platform(Id);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.Move(IsArchived ? paths.ArchivedPlatform(Id) : paths.Platform(Id), target, overwrite: true);
        return this with { IsArchived = archived };
    }

    /// <summary>Deletes the JSON file</summary>
    /// <exception cref="IOException">The file can't be deleted</exception>
    /// <exception cref="UnauthorizedAccessException">The file can't be deleted</exception>
    public void Delete(PocketPaths paths) => File.Delete(IsArchived ? paths.ArchivedPlatform(Id) : paths.Platform(Id));

    private static void Set(JsonObject node, string name, string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            node.Remove(name);
        }
        else
        {
            node[name] = value.Trim();
        }
    }

    private sealed record PlatformFile(PlatformContent? Platform);

    private sealed record PlatformContent(string? Name, string? Category, string? Manufacturer, int? Year);
}

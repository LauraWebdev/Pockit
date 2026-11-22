using System.Diagnostics;
using Pockit.Core.Storage;

namespace Pockit.Core.Cores;

/// <summary>A core in <c>Cores/{id}</c></summary>
/// <param name="Id">The folder name, <c>{author}.{shortname}</c></param>
/// <param name="Metadata">From <c>core.json</c>, empty when <paramref name="Problem"/> is set</param>
/// <param name="Framework">From <c>core.json</c>, empty when <paramref name="Problem"/> is set</param>
/// <param name="Updaters">From <c>updaters.json</c>, or <see langword="null"/></param>
/// <param name="Problem">Why <c>core.json</c> couldn't be read, or <see langword="null"/></param>
public sealed record InstalledCore(string Id, CoreMetadata Metadata, CoreFramework Framework, CoreUpdaters? Updaters, string? Problem = null)
{
    public bool IsBroken => Problem is not null;

    public string Author => Metadata.Author ?? Id.Split('.')[0];

    public string Name => Metadata.Shortname ?? (Id.Contains('.') ? Id[(Id.IndexOf('.') + 1)..] : Id);

    public CoreFeatures Features => CoreFeatures.From(Framework);

    /// <summary>Reads one core folder. A broken <c>core.json</c> gives a core with <see cref="Problem"/> set instead of an exception</summary>
    public static async Task<InstalledCore> LoadAsync(PocketPaths paths, string id, CancellationToken cancellationToken = default)
    {
        var folder = paths.Core(id);
        var updaters = await CoreFiles.ReadUpdatersAsync(folder, cancellationToken).ConfigureAwait(false);
        try
        {
            var (metadata, framework) = await CoreFiles.ReadCoreJsonAsync(folder, cancellationToken).ConfigureAwait(false);
            return new InstalledCore(id, metadata, framework, updaters);
        }
        catch (Exception e) when (e is InvalidDataException or FileNotFoundException or IOException or UnauthorizedAccessException)
        {
            return new InstalledCore(id, new CoreMetadata(), new CoreFramework(), updaters, e.Message);
        }
    }

    /// <summary>Reads every folder in <c>Cores</c>, sorted by id</summary>
    /// <exception cref="IOException">The card can't be read</exception>
    /// <exception cref="UnauthorizedAccessException">The card can't be read</exception>
    public static async Task<IReadOnlyList<InstalledCore>> LoadAllAsync(PocketPaths paths, CancellationToken cancellationToken = default)
    {
        if (!Directory.Exists(paths.Cores))
        {
            return [];
        }

        var ids = Directory.EnumerateDirectories(paths.Cores)
            .Select(Path.GetFileName)
            .OfType<string>()
            .Where(name => !name.StartsWith('.'))
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var cores = new InstalledCore[ids.Length];
        for (var i = 0; i < ids.Length; i++)
        {
            cores[i] = await LoadAsync(paths, ids[i], cancellationToken).ConfigureAwait(false);
            if (cores[i].IsBroken)
            {
                Trace.TraceWarning($"Core {ids[i]} can't be read: {cores[i].Problem}");
            }
        }

        return cores;
    }
}

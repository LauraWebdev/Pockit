using Pockit.Core.Storage;

namespace Pockit.Core.Cores;

/// <param name="RemoveMovedFiles">Delete files with the same name</param>
public sealed record InstallOptions(bool RemoveMovedFiles = true);

/// <summary>Progress of an install</summary>
public readonly record struct InstallProgress(int FilesDone, int FilesTotal);

/// <param name="InstalledCores">Ids of the cores the package contained</param>
/// <param name="Replacements">Installed cores the new ones replace</param>
public sealed record InstallResult(IReadOnlyList<string> InstalledCores, IReadOnlyList<CoreReplacement> Replacements);

/// <summary>Writes the files of a <see cref="CorePackage"/> to the card</summary>
public static class CoreInstaller
{
    private static readonly Dictionary<string, int> UniqueNameDepth = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Cores"] = 2,
        ["Assets"] = 3,
        ["Presets"] = 3,
    };

    /// <param name="selectedPaths">The <see cref="PackageFile.Path"/>s to install</param>
    /// <exception cref="IOException">The card can't be written</exception>
    /// <exception cref="UnauthorizedAccessException">The card can't be written</exception>
    /// <exception cref="InvalidDataException">The ZIP is broken</exception>
    public static async Task<InstallResult> InstallAsync(PocketPaths paths, CorePackage package, IReadOnlySet<string> selectedPaths, InstallOptions options, IProgress<InstallProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        var files = package.Files.Where(f => selectedPaths.Contains(f.Path)).ToArray();
        progress?.Report(new InstallProgress(0, files.Length));

        for (var i = 0; i < files.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var file = files[i];
            var target = paths.Resolve(file.TargetPath);

            if (options.RemoveMovedFiles)
            {
                RemoveMovedCopies(paths, target);
            }

            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            var temp = target + ".pockit-tmp";
            try
            {
                await using (var source = package.OpenFile(file.Path))
                await using (var output = File.Create(temp))
                {
                    await source.CopyToAsync(output, cancellationToken).ConfigureAwait(false);
                }

                File.Move(temp, target, overwrite: true);
            }
            finally
            {
                File.Delete(temp);
            }

            progress?.Report(new InstallProgress(i + 1, files.Length));
        }

        var installed = package.CoreIds
            .Where(id => files.Any(f => f.Path.Equals($"Cores/{id}/{CoreFiles.CoreJson}", StringComparison.OrdinalIgnoreCase)))
            .ToArray();

        var replacements = new List<CoreReplacement>();
        foreach (var id in installed)
        {
            replacements.AddRange(await ReplacedCores.FindAsync(paths, id, cancellationToken).ConfigureAwait(false));
        }

        return new InstallResult(installed, replacements);
    }

    /// <summary>Deletes files named like <paramref name="target"/> elsewhere in its <c>Cores/{id}</c>, <c>Assets/{platform}/{common|id}</c> or <c>Presets/{id}/{kind}</c> folder</summary>
    private static void RemoveMovedCopies(PocketPaths paths, string target)
    {
        var parts = paths.Relative(target).Split('/');
        if (!UniqueNameDepth.TryGetValue(parts[0], out var depth) || parts.Length <= depth)
        {
            return;
        }

        var root = paths.Resolve(string.Join('/', parts[..depth]));
        if (!Directory.Exists(root))
        {
            return;
        }

        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, MatchCasing = MatchCasing.CaseInsensitive };
        foreach (var copy in Directory.EnumerateFiles(root, Path.GetFileName(target), options).ToArray())
        {
            if (!string.Equals(Path.GetFullPath(copy), target, StringComparison.OrdinalIgnoreCase))
            {
                File.Delete(copy);
            }
        }
    }
}

using Pockit.Core.Storage;

namespace Pockit.Core.Cores;

/// <param name="RemoveMovedFiles">Delete files with the same name</param>
public sealed record InstallOptions(bool RemoveMovedFiles = true);

/// <summary>Progress of an install</summary>
/// <param name="BytesDone">Bytes that are on the card</param>
/// <param name="BytesPerSecond">The write speed of the card, or <see langword="null"/> while unknown</param>
public readonly record struct InstallProgress(int FilesDone, int FilesTotal, long BytesDone = 0, long BytesTotal = 0, double? BytesPerSecond = null)
{
    public bool IsSlow => BytesPerSecond < WriteSpeed.SlowBytesPerSecond;
}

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
        var bytesTotal = files.Sum(f => f.Size);
        var writer = new CardWriter();
        InstallProgress Progress(int filesDone) => new(filesDone, files.Length, writer.BytesWritten, bytesTotal, writer.Speed.BytesPerSecond);
        progress?.Report(Progress(0));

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
                var filesDone = i;
                await using (var source = package.OpenFile(file.Path))
                {
                    await writer.WriteAsync(source, temp, progress is null ? null : () => progress.Report(Progress(filesDone)), cancellationToken).ConfigureAwait(false);
                }

                File.Move(temp, target, overwrite: true);
            }
            finally
            {
                File.Delete(temp);
            }

            progress?.Report(Progress(i + 1));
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

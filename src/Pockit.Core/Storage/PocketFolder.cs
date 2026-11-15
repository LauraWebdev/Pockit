namespace Pockit.Core.Storage;

/// <summary>Why a folder can't be used as an Analogue Pocket root</summary>
public enum PocketFolderProblem
{
    None,
    NotFound,
    AccessDenied,
    MissingDeviceFile,
    MissingFolders,
    InvalidDeviceFile,
}

/// <summary>The result of <see cref="PocketFolder.CheckAsync"/></summary>
/// <param name="Path">The full path that was checked</param>
/// <param name="Problem">What is wrong, or <see cref="PocketFolderProblem.None"/></param>
/// <param name="Device">The parsed device file when the folder is valid</param>
/// <param name="MissingFolders">The required folders that don't exist, for <see cref="PocketFolderProblem.MissingFolders"/></param>
/// <param name="Detail">Technical detail for logs</param>
public sealed record PocketFolderCheck(
    string Path,
    PocketFolderProblem Problem,
    DeviceInfo? Device = null,
    IReadOnlyList<string>? MissingFolders = null,
    string? Detail = null)
{
    public bool IsValid => Problem == PocketFolderProblem.None && Device is not null;
}

/// <summary>
/// Checks whether a folder is a valid root
/// A root has <c>Analogue_Pocket.json</c> plus the <c>Assets</c> and <c>Cores</c> folders and the device file must parse with <see cref="DeviceInfo"/>.
/// </summary>
public static class PocketFolder
{
    public static IReadOnlyList<string> RequiredFolders { get; } = ["Assets", "Cores"];

    public static async Task<PocketFolderCheck> CheckAsync(string path, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        string fullPath;
        try
        {
            fullPath = Path.GetFullPath(path);
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return new PocketFolderCheck(path, PocketFolderProblem.NotFound, Detail: e.Message);
        }

        if (!Directory.Exists(fullPath))
        {
            return new PocketFolderCheck(fullPath, PocketFolderProblem.NotFound);
        }

        if (!File.Exists(Path.Combine(fullPath, DeviceInfo.FileName)))
        {
            // File.Exists fails for unreadable folders as well
            // Checking if folder is readable
            try
            {
                using var entries = Directory.EnumerateFileSystemEntries(fullPath).GetEnumerator();
                entries.MoveNext();
            }
            catch (Exception e) when (e is UnauthorizedAccessException or IOException)
            {
                return new PocketFolderCheck(fullPath, PocketFolderProblem.AccessDenied, Detail: e.Message);
            }

            return new PocketFolderCheck(fullPath, PocketFolderProblem.MissingDeviceFile);
        }

        // Check for required folders missing
        var missing = RequiredFolders.Where(name => !Directory.Exists(Path.Combine(fullPath, name))).ToArray();
        if (missing.Length > 0)
        {
            return new PocketFolderCheck(fullPath, PocketFolderProblem.MissingFolders, MissingFolders: missing);
        }

        // Check for Analogue_Pocket.json
        try
        {
            var device = await DeviceInfo.LoadAsync(fullPath, cancellationToken).ConfigureAwait(false);
            return new PocketFolderCheck(fullPath, PocketFolderProblem.None, device);
        }
        catch (InvalidDataException e)
        {
            return new PocketFolderCheck(fullPath, PocketFolderProblem.InvalidDeviceFile, Detail: e.Message);
        }
        catch (UnauthorizedAccessException e)
        {
            return new PocketFolderCheck(fullPath, PocketFolderProblem.AccessDenied, Detail: e.Message);
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            // Removed between the checks above and the read
            return new PocketFolderCheck(fullPath, PocketFolderProblem.NotFound, Detail: e.Message);
        }
        catch (IOException e)
        {
            return new PocketFolderCheck(fullPath, PocketFolderProblem.AccessDenied, Detail: e.Message);
        }
    }
}

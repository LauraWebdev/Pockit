namespace Pockit.Core.Storage;

/// <summary>A firmware update file found in a storage root</summary>
/// <param name="FilePath">The full path to the firmware file</param>
/// <param name="Version">The version or <see langword="null"/> when unknown</param>
public sealed record FirmwareUpdate(string FilePath, FirmwareVersion? Version)
{
    private const string FileNamePrefix = "pocket_firmware_";

    /// <summary>Finds a firmware update directly in a storage root</summary>
    /// <param name="rootPath">The path to inspect</param>
    /// <returns>All matching files</returns>
    /// <exception cref="DirectoryNotFoundException">The root does not exist</exception>
    /// <exception cref="UnauthorizedAccessException">The root cannot be read</exception>
    public static IReadOnlyList<FirmwareUpdate> Discover(string rootPath)
    {
        return Directory.EnumerateFiles(rootPath, "*", SearchOption.TopDirectoryOnly)
            .Where(IsCandidateFile)
            .Select(Create)
            .OrderBy(update => update.FilePath, StringComparer.OrdinalIgnoreCase)
            .ThenBy(update => update.FilePath, StringComparer.Ordinal)
            .ToArray();
    }

    /// <summary>Compares this update with firmware already installed</summary>
    /// <returns><see langword="true"/> when newer, <see langword="false"/> when not newer, or <see langword="null"/> when the version is unknown</returns>
    public bool? IsNewerThan(FirmwareVersion installedVersion)
    {
        return Version is { } version ? version.CompareTo(installedVersion) > 0 : null;
    }

    /// <summary>Checks if a fileName is a valid firmware name</summary>
    public static bool IsFirmwareFileName(string? fileName)
    {
        return !string.IsNullOrEmpty(fileName)
            && Path.GetFileName(fileName) == fileName
            && fileName.IndexOfAny(Path.GetInvalidFileNameChars()) < 0
            && fileName.StartsWith(FileNamePrefix, StringComparison.OrdinalIgnoreCase)
            && fileName.EndsWith(".bin", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsCandidateFile(string path) => IsFirmwareFileName(Path.GetFileName(path));

    private static FirmwareUpdate Create(string path)
    {
        var fullPath = Path.GetFullPath(path);
        var fileName = Path.GetFileNameWithoutExtension(fullPath);
        var versionText = fileName[FileNamePrefix.Length..];
        return new FirmwareUpdate(fullPath, FirmwareVersion.TryParseFileVersion(versionText, out var version) && IsReleased(version) ? version : null);
    }

    /// <summary>Betas were only released for 1.1, numbered 2 to 6</summary>
    private static bool IsReleased(FirmwareVersion version) =>
        version.Beta is not { } beta || (version is { Major: 1, Minor: 1 } && beta is >= 2 and <= 6);
}
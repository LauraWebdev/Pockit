using System.Globalization;
using System.Text.RegularExpressions;

namespace Pockit.Core.Storage;

/// <summary>A firmware update file found in a storage root</summary>
/// <param name="FilePath">The full path to the firmware file</param>
/// <param name="Version">The version or <see langword="null"/> when unknown</param>
public sealed partial record FirmwareUpdate(string FilePath, FirmwareVersion? Version)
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
        return Version is { } version ? Compare(version, installedVersion) > 0 : null;
    }

    private static bool IsCandidateFile(string path)
    {
        var fileName = Path.GetFileName(path);
        return fileName.StartsWith(FileNamePrefix, StringComparison.OrdinalIgnoreCase)
            && fileName.EndsWith(".bin", StringComparison.OrdinalIgnoreCase);
    }

    private static FirmwareUpdate Create(string path)
    {
        var fullPath = Path.GetFullPath(path);
        var fileName = Path.GetFileNameWithoutExtension(fullPath);
        var versionText = fileName[FileNamePrefix.Length..];
        return new FirmwareUpdate(fullPath, TryParseVersion(versionText, out var version) ? version : null);
    }

    private static bool TryParseVersion(string versionText, out FirmwareVersion version)
    {
        version = default;

        var match = VersionPattern().Match(versionText);
        if (!match.Success
            || !TryParseNumber(match.Groups["major"].Value, out var major)
            || !TryParseNumber(match.Groups["minor"].Value, out var minor))
        {
            return false;
        }

        int? beta = null;
        if (match.Groups["beta"].Success)
        {
            if (major != 1 || minor != 1
                || !TryParseNumber(match.Groups["beta"].Value, out var betaNumber)
                || betaNumber is < 2 or > 6)
            {
                return false;
            }

            beta = betaNumber;
        }

        version = new FirmwareVersion(major, minor, beta);
        return true;
    }

    private static int Compare(FirmwareVersion candidate, FirmwareVersion installed)
    {
        var majorComparison = candidate.Major.CompareTo(installed.Major);
        if (majorComparison != 0)
        {
            return majorComparison;
        }

        var minorComparison = candidate.Minor.CompareTo(installed.Minor);
        if (minorComparison != 0)
        {
            return minorComparison;
        }

        if (candidate.Beta is null)
        {
            return installed.Beta is null ? 0 : 1;
        }

        return installed.Beta is { } installedBeta
            ? candidate.Beta.Value.CompareTo(installedBeta)
            : -1;
    }

    private static bool TryParseNumber(string digits, out int value)
    {
        return int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out value);
    }

    [GeneratedRegex(@"^(?<major>\d+)_(?<minor>\d+)(?:_beta_(?<beta>\d+))?$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex VersionPattern();
}
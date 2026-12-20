using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Pockit.Core.Storage;

/// <summary>
/// An Analogue Pocket firmware version
/// </summary>
public readonly partial record struct FirmwareVersion(int Major, int Minor, int? Beta = null) : IComparable<FirmwareVersion>
{
    /// <summary>High nibble of the runtime byte that marks a 1.1 beta build.</summary>
    private const int BetaMarker = 0xB;

    /// <summary>
    /// Decodes <c>firmware.runtime.byte</c>: Examples: 0x25 -> 2.5, 0x13 -> 1.3;
    /// Beta versions have a leading 0xB: Example: 0xB7 -> Beta 7
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a valid byte</exception>
    public static FirmwareVersion FromRuntimeByte(int runtimeByte)
    {
        if (runtimeByte is < 0 or > 0xFF)
        {
            throw new ArgumentOutOfRangeException(nameof(runtimeByte), runtimeByte, "The firmware runtime byte must be between 0 and 255.");
        }
        
        var high = runtimeByte >> 4; // First 4 bytes are the major version
        var low = runtimeByte & 0xF; // Lowers are the minor version

        return high == BetaMarker ? new FirmwareVersion(1, 1, low) : new FirmwareVersion(high, low);
    }

    /// <summary>
    /// Parses a version string as used by <c>core.json</c> and <c>Analogue_Pocket.json</c>
    /// </summary>
    public static bool TryParse([NotNullWhen(true)] string? text, out FirmwareVersion version) => TryParse(text?.Trim(), VersionPattern(), out version);

    /// <summary>
    /// Parses the version in a firmware file name
    /// </summary>
    public static bool TryParseFileVersion([NotNullWhen(true)] string? text, out FirmwareVersion version) => TryParse(text, FileVersionPattern(), out version);

    private static bool TryParse(string? text, Regex pattern, out FirmwareVersion version)
    {
        version = default;
        if (text is null)
        {
            return false;
        }

        var match = pattern.Match(text);
        if (!match.Success
            || !TryParseNumber(match.Groups["major"].Value, out var major)
            || !TryParseNumber(match.Groups["minor"].Value, out var minor))
        {
            return false;
        }

        int? beta = null;
        if (match.Groups["beta"].Success)
        {
            if (!TryParseNumber(match.Groups["beta"].Value, out var betaNumber))
            {
                return false;
            }

            beta = betaNumber;
        }

        version = new FirmwareVersion(major, minor, beta);
        return true;
    }

    /// <summary>
    /// True if this (device) firmware is new enough for a core that requires <paramref name="required"/>
    /// </summary>
    public bool MeetsRequirement(FirmwareVersion required) {
        return Major > required.Major || (Major == required.Major && Minor >= required.Minor);
    }

    /// <summary>
    /// Orders by major and minor. A beta comes before the release with the same number, and betas are ordered by their number
    /// </summary>
    public int CompareTo(FirmwareVersion other)
    {
        var majorComparison = Major.CompareTo(other.Major);
        if (majorComparison != 0)
        {
            return majorComparison;
        }

        var minorComparison = Minor.CompareTo(other.Minor);
        if (minorComparison != 0)
        {
            return minorComparison;
        }

        if (Beta is null)
        {
            return other.Beta is null ? 0 : 1;
        }

        return other.Beta is { } otherBeta ? Beta.Value.CompareTo(otherBeta) : -1;
    }

    public override string ToString()
    {
        return Beta is { } beta
            ? string.Create(CultureInfo.InvariantCulture, $"{Major}.{Minor}-beta-{beta}")
            : string.Create(CultureInfo.InvariantCulture, $"{Major}.{Minor}");
    }

    private static bool TryParseNumber(string digits, out int value) {
        return int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out value);
    }

    [GeneratedRegex(@"^(?<major>\d+)\.(?<minor>\d+)(?:-beta-(?<beta>\d+))?$", RegexOptions.CultureInvariant)]
    private static partial Regex VersionPattern();

    [GeneratedRegex(@"^(?<major>\d+)_(?<minor>\d+)(?:_beta_(?<beta>\d+))?$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex FileVersionPattern();
}

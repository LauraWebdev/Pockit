using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Pockit.Core.Updates;

public sealed partial record AppVersion(int Major, int Minor, int Patch, string? Suffix = null) : IComparable<AppVersion>
{
    public static bool TryParse([NotNullWhen(true)] string? text, [NotNullWhen(true)] out AppVersion? version)
    {
        version = null;
        var match = Pattern().Match(text?.Trim() ?? string.Empty);
        if (!match.Success
            || !TryParseNumber(match.Groups[1].Value, out var major)
            || !TryParseNumber(match.Groups[2].Value, out var minor)
            || !TryParseNumber(match.Groups[3].Value, out var patch))
        {
            return false;
        }

        version = new AppVersion(major, minor, patch, match.Groups[4].Success ? match.Groups[4].Value : null);
        return true;
    }

    public int CompareTo(AppVersion? other)
    {
        if (other is null)
        {
            return 1;
        }

        var numbers = (Major, Minor, Patch).CompareTo((other.Major, other.Minor, other.Patch));
        if (numbers != 0)
        {
            return numbers;
        }

        return (Suffix, other.Suffix) switch
        {
            (null, null) => 0,
            (null, _) => 1,
            (_, null) => -1,
            var (left, right) => CompareSuffix(left.Split('.'), right.Split('.')),
        };
    }

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Major}.{Minor}.{Patch}") + (Suffix is null ? string.Empty : $"-{Suffix}");

    private static int CompareSuffix(string[] left, string[] right)
    {
        foreach (var (a, b) in left.Zip(right))
        {
            var isNumberA = TryParseNumber(a, out var numberA);
            var isNumberB = TryParseNumber(b, out var numberB);
            var result = (isNumberA, isNumberB) switch
            {
                (true, true) => numberA.CompareTo(numberB),
                (true, false) => -1,
                (false, true) => 1,
                _ => string.CompareOrdinal(a, b),
            };
            if (result != 0)
            {
                return result;
            }
        }

        return left.Length.CompareTo(right.Length);
    }

    private static bool TryParseNumber(string text, out int value) => int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value);

    [GeneratedRegex(@"^v?(\d+)\.(\d+)\.(\d+)(?:-([0-9A-Za-z.-]+))?(?:\+.*)?$", RegexOptions.CultureInvariant)]
    private static partial Regex Pattern();
}

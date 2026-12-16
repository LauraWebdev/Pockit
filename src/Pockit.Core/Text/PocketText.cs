using System.Text;
using System.Text.RegularExpressions;
using System.Text.Unicode;

namespace Pockit.Core.Text;

/// <summary>Reads the metadata Pocket writes into screenshots and save states</summary>
public static partial class PocketText
{
    // Needed to decode non-ascii characters like accents
    private static readonly Encoding CodePage437 = CodePagesEncodingProvider.Instance.GetEncoding(437)!;

    /// <summary>Decodes a field</summary>
    /// <remarks>UTF-8 when valid, code page 437 otherwise</remarks>
    public static string DecodeField(ReadOnlySpan<byte> field)
    {
        var bytes = new byte[field.Length];
        var length = 0;
        foreach (var b in field)
        {
            if (b != 0)
            {
                bytes[length++] = b;
            }
        }

        var text = bytes.AsSpan(0, length);
        var decoded = Utf8.IsValid(text) ? Encoding.UTF8.GetString(text) : CodePage437.GetString(text);
        return decoded.Normalize(NormalizationForm.FormC).Trim();
    }

    public static string GameName(string fileName) => FileExtension().Replace(fileName, string.Empty);

    [GeneratedRegex(@"\.[A-Za-z0-9]{1,4}$")]
    private static partial Regex FileExtension();
}

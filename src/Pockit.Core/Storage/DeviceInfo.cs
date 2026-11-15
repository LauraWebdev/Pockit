using System.Globalization;
using System.Text.Json;

namespace Pockit.Core.Storage;

/// <summary>
/// Metadata of an Analogue Pocket. Data is read from the JSON file in root. The destination can be an SD Card, a device in USB mode or a folder path.
/// </summary>
public sealed record DeviceInfo(
    string? Product,
    string? FirmwareName,
    FirmwareVersion FirmwareVersion,
    DateOnly? FirmwareBuildDate)
{
    public const string FileName = "Analogue_Pocket.json";

    /// <summary>Reads and parses <c>Analogue_Pocket.json</c> from <paramref name="rootPath"/></summary>
    /// <exception cref="FileNotFoundException">The <paramref name="rootPath"/> has no <c>Analogue_Pocket.json</c></exception>
    /// <exception cref="DirectoryNotFoundException">The <paramref name="rootPath"/> doesn't exist</exception>
    /// <exception cref="InvalidDataException">The file isn't valid JSON</exception>
    public static async Task<DeviceInfo> LoadAsync(string rootPath, CancellationToken cancellationToken = default)
    {
        var path = Path.Combine(rootPath, FileName);
        var json = await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false);
        return Parse(json, path);
    }

    /// <summary>Parses the contents of <c>Analogue_Pocket.json</c></summary>
    /// <param name="json">The file contents</param>
    /// <param name="source">Shown in error messages</param>
    /// <exception cref="InvalidDataException">The text isn't valid JSON</exception>
    public static DeviceInfo Parse(string json, string source = FileName)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException e)
        {
            throw new InvalidDataException($"{source} is not valid JSON: {e.Message}", e);
        }

        using (document)
        {
            // Check JSON validity
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                throw Invalid(source, "expected a JSON object at the top level");
            }

            // Get firmware.runtime
            if (!TryGetObject(root, "firmware", out var firmware) || !TryGetObject(firmware, "runtime", out var runtime))
            {
                throw Invalid(source, "'firmware.runtime' is missing");
            }

            // Get firmware.runtime.byte
            if (!runtime.TryGetProperty("byte", out var byteElement)
                || byteElement.ValueKind != JsonValueKind.Number
                || !byteElement.TryGetInt32(out var runtimeByte))
            {
                throw Invalid(source, "'firmware.runtime.byte' is missing or not a whole number");
            }

            // Get FirmwareVersion
            FirmwareVersion version;
            try
            {
                version = FirmwareVersion.FromRuntimeByte(runtimeByte);
            }
            catch (ArgumentOutOfRangeException)
            {
                throw Invalid(source, $"'firmware.runtime.byte' is {runtimeByte}, expected 0-255");
            }

            return new DeviceInfo(
                Product: GetString(root, "product"),
                FirmwareName: GetString(runtime, "name"),
                FirmwareVersion: version,
                FirmwareBuildDate: ParseDate(GetString(runtime, "build_date")));
        }
    }

    private static InvalidDataException Invalid(string source, string problem) {
        return new InvalidDataException($"{source} doesn't look like a Pocket device file: {problem}.");
    }

    private static bool TryGetObject(JsonElement parent, string name, out JsonElement value)
    {
        return parent.TryGetProperty(name, out value) && value.ValueKind == JsonValueKind.Object;
    }

    private static string? GetString(JsonElement parent, string name)
    {
        return parent.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    }

    private static DateOnly? ParseDate(string? text)
    {
        return DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;
    }
}

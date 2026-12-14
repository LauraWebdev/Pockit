using System.Text.Json;
using System.Text.Json.Serialization;
using Pockit.Core.Json;

namespace Pockit.Core.Cores;

/// <summary>A file slot of a core from <c>data.json</c></summary>
public sealed record DataSlot
{
    [JsonConverter(typeof(PocketNumberConverter))]
    public long Id { get; init; }

    public string? Name { get; init; }

    public bool Required { get; init; }

    public SlotParameters Parameters { get; init; }

    public bool Nonvolatile { get; init; }

    /// <summary>A fixed file the core loads, eg: <c>bios.rom</c></summary>
    public string? Filename { get; init; }

    public IReadOnlyList<string>? AlternateFilenames { get; init; }

    public string? Md5 { get; init; }

    public IReadOnlyList<string>? Extensions { get; init; }
}

/// <summary>
/// The <c>parameters</c> of a data slot. <c>data.json</c> stores them as flags
/// </summary>
/// <param name="CoreSpecific">The file lives in <c>Assets/{platform}/{coreId}</c> instead of <c>Assets/{platform}/common</c></param>
/// <param name="InstanceJson">The slot is filled from instance JSON files</param>
/// <param name="PlatformIndex">Which entry of <c>platform_ids</c> the file belongs to</param>
[JsonConverter(typeof(SlotParametersConverter))]
public readonly record struct SlotParameters(bool CoreSpecific, bool InstanceJson, int PlatformIndex)
{
    private const long CoreSpecificBit = 1 << 1;
    private const long InstanceJsonBit = 1 << 4;
    private const int PlatformIndexShift = 24;

    // Fetch data from the bit fields
    public static SlotParameters FromBits(long bits) => new(
        (bits & CoreSpecificBit) != 0,
        (bits & InstanceJsonBit) != 0,
        (int)((bits >> PlatformIndexShift) & 0b11));

    public long ToBits() => (CoreSpecific ? CoreSpecificBit : 0) | (InstanceJson ? InstanceJsonBit : 0) | ((long)PlatformIndex << PlatformIndexShift);
}

public sealed class SlotParametersConverter : JsonConverter<SlotParameters>
{
    private static readonly PocketNumberConverter Number = new();

    public override SlotParameters Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null)
        {
            return default;
        }

        if (reader.TokenType != JsonTokenType.StartObject)
        {
            return SlotParameters.FromBits(Number.Read(ref reader, typeof(long), options));
        }

        using var document = JsonDocument.ParseValue(ref reader);
        var root = document.RootElement;
        return new SlotParameters(
            GetBool(root, "core_specific_file"),
            GetBool(root, "instance_json"),
            root.TryGetProperty("platform_index", out var index) && index.TryGetInt32(out var value) ? value : 0);
    }

    public override void Write(Utf8JsonWriter writer, SlotParameters value, JsonSerializerOptions options) => writer.WriteNumberValue(value.ToBits());

    private static bool GetBool(JsonElement element, string name) => element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;
}

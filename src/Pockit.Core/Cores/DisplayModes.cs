using System.Globalization;
using System.Text.Json.Nodes;
using Pockit.Core.Json;
using Pockit.Core.Storage;

namespace Pockit.Core.Cores;

/// <summary>A display mode the Pocket can apply</summary>
/// <param name="Id">The id, eg: <c>0x10</c></param>
/// <param name="Group">The devices it belongs to, eg: <c>Game Boy</c></param>
/// <param name="NeedsConfirmation">Original Game Boy modes expect a core that sends the Game Boy's colors</param>
public sealed record DisplayMode(int Id, string Name, string Group, bool NeedsConfirmation = false)
{
    public string HexId => "0x" + Id.ToString("X2", CultureInfo.InvariantCulture);

    /// <summary>Source: Analogue's display mode table</summary>
    public static IReadOnlyList<DisplayMode> All { get; } =
    [
        new(0x10, "CRT Trinitron", "CRT"),
        new(0x20, "Greyscale LCD", "Generic"),
        new(0x30, "Reflective Color LCD", "Generic"),
        new(0x40, "Backlit Color LCD", "Generic"),
        new(0x21, "Original GB DMG", "Game Boy", NeedsConfirmation: true),
        new(0x22, "Original GBP", "Game Boy", NeedsConfirmation: true),
        new(0x23, "Original GBP Light", "Game Boy", NeedsConfirmation: true),
        new(0x31, "Original GBC LCD", "Game Boy Color"),
        new(0x32, "Original GBC LCD+", "Game Boy Color"),
        new(0x41, "Original GBA LCD", "Game Boy Advance"),
        new(0x42, "Original GBA SP 101", "Game Boy Advance"),
        new(0x51, "Original GG", "Game Gear"),
        new(0x52, "Original GG+", "Game Gear"),
        new(0x61, "Original NGP", "Neo Geo Pocket"),
        new(0x62, "Original NGPC", "Neo Geo Pocket"),
        new(0x63, "Original NGPC+", "Neo Geo Pocket"),
        new(0x71, "TurboExpress", "PC Engine"),
        new(0x72, "PC Engine LT", "PC Engine"),
        new(0x81, "Original Lynx", "Lynx"),
        new(0x82, "Original Lynx+", "Lynx"),
        new(0xE0, "Pinball Neon Matrix", "Special"),
        new(0xE1, "Vacuum Fluorescent", "Special"),
    ];
}

/// <summary>
/// The display modes a core offers, from <c>video.display_modes</c> of <c>Cores/{id}/video.json</c>
/// </summary>
public sealed class CoreDisplayModes
{
    public const int MaxModes = 16;

    private readonly JsonObject _file;

    private CoreDisplayModes(string path, JsonObject file, IReadOnlySet<int> enabled)
    {
        Path = path;
        _file = file;
        Enabled = enabled;
    }

    public string Path { get; }

    public IReadOnlySet<int> Enabled { get; private set; }

    public bool IsOverLimit => Enabled.Count > MaxModes;

    /// <exception cref="InvalidDataException">The file isn't valid</exception>
    /// <exception cref="IOException">The card can't be read</exception>
    /// <exception cref="UnauthorizedAccessException">The card can't be read</exception>
    public static async Task<CoreDisplayModes> LoadAsync(PocketPaths paths, string coreId, CancellationToken cancellationToken = default)
    {
        var path = System.IO.Path.Combine(paths.Core(coreId), "video.json");
        var root = await PocketJson.ReadNodeAsync(path, cancellationToken).ConfigureAwait(false) as JsonObject ?? new JsonObject
        {
            ["video"] = new JsonObject { ["magic"] = "APF_VER_1", ["scaler_modes"] = new JsonArray() }
        };

        var enabled = new HashSet<int>();
        foreach (var mode in (root["video"]?["display_modes"] as JsonArray ?? []).OfType<JsonObject>())
        {
            var id = mode["id"];
            var text = id?.GetValueKind() == System.Text.Json.JsonValueKind.String ? id.GetValue<string>() : id?.ToJsonString();
            if (PocketNumberConverter.TryParse(text, out var value))
            {
                enabled.Add((int)value);
            }
        }

        return new CoreDisplayModes(path, root, enabled);
    }

    /// <summary>Replaces the enabled modes</summary>
    /// <exception cref="ArgumentException">More than <see cref="MaxModes"/> modes</exception>
    /// <exception cref="IOException">The card can't be written</exception>
    /// <exception cref="UnauthorizedAccessException">The card can't be written</exception>
    public async Task SaveAsync(IEnumerable<int> modes, CancellationToken cancellationToken = default)
    {
        var sorted = modes.Distinct().Order().ToArray();
        if (sorted.Length > MaxModes && sorted.Length > Enabled.Count)
        {
            throw new ArgumentException($"The Pocket supports up to {MaxModes} display modes, got {sorted.Length}.", nameof(modes));
        }

        if (_file["video"] is not JsonObject video)
        {
            video = new JsonObject { ["magic"] = "APF_VER_1", ["scaler_modes"] = new JsonArray() };
            _file["video"] = video;
        }

        video["display_modes"] = new JsonArray(sorted
            .Select(id => (JsonNode)new JsonObject { ["id"] = "0x" + id.ToString("X2", CultureInfo.InvariantCulture) })
            .ToArray());

        await PocketJson.WriteFileAsync(Path, _file, cancellationToken).ConfigureAwait(false);
        Enabled = sorted.ToHashSet();
    }
}

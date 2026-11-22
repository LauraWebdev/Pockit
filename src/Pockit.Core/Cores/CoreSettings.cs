using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Pockit.Core.Json;
using Pockit.Core.Storage;

namespace Pockit.Core.Cores;

public enum InteractType
{
    Unknown,
    Radio,
    Check,
    Slider,
    List,
    Number,
    Action,
}

public sealed record InteractOption(long Value, string Name);

/// <summary>The range of a <see cref="InteractType.Slider"/></summary>
/// <param name="Signed">Shows a + for positive values</param>
public sealed record SliderRange(long Min, long Max, long SmallStep, long LargeStep, bool Signed);

/// <summary>One entry of the core's <c>interact.json</c></summary>
/// <param name="Persist">The Pocket keeps the value</param>
/// <param name="DefaultValue">For lists the index of the option</param>
/// <param name="WritesHex">The file uses hex strings for this value</param>
/// <param name="Group">Radio buttons are exclusive</param>
public sealed record InteractVariable(long Id, string Name, InteractType Type, bool Persist, long DefaultValue, bool WritesHex, long? Group, IReadOnlyList<InteractOption> Options, SliderRange? Slider)
{
    public bool IsEditable => Persist && Type is InteractType.Radio or InteractType.Check or InteractType.Slider or InteractType.List;
}

/// <summary>
/// The settings of a core and the values picked for them.
/// Source: <c>Cores/{id}/interact.json</c> or <c>Presets/{id}/Interact/{preset}</c>, saved in <c>Settings/{id}/Interact</c>
/// </summary>
public sealed class CoreSettings
{
    private const string Magic = "APF_VER_1";

    // Values of unknown variables are kept as they are
    private readonly Dictionary<long, JsonObject> _saved;

    private CoreSettings(string valuesPath, IReadOnlyList<InteractVariable> variables, Dictionary<long, JsonObject> saved)
    {
        ValuesPath = valuesPath;
        Variables = variables;
        _saved = saved;
    }

    public string ValuesPath { get; }

    public IReadOnlyList<InteractVariable> Variables { get; }

    /// <summary>The presets of a core relative to <c>Presets/{id}/Interact</c></summary>
    public static IReadOnlyList<string> ListPresets(PocketPaths paths, string coreId)
    {
        var folder = Path.Combine(paths.CorePresets(coreId), "Interact");
        if (!Directory.Exists(folder))
        {
            return [];
        }

        return Directory.EnumerateFiles(folder, "*.json", SearchOption.AllDirectories)
            .Select(file => Path.GetRelativePath(folder, file).Replace('\\', '/'))
            .Where(file => !file.Split('/').Any(part => part.StartsWith('.')))
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    /// <param name="preset">A path from <see cref="ListPresets"/>, or <see langword="null"/></param>
    /// <exception cref="InvalidDataException">The menu or the saved values aren't valid</exception>
    /// <exception cref="IOException">The card can't be read</exception>
    /// <exception cref="UnauthorizedAccessException">The card can't be read</exception>
    public static async Task<CoreSettings> LoadAsync(PocketPaths paths, string coreId, string? preset = null, CancellationToken cancellationToken = default)
    {
        string menuPath, valuesPath;
        if (preset is null)
        {
            menuPath = Path.Combine(paths.Core(coreId), "interact.json");
            valuesPath = Path.Combine(paths.CoreSettings(coreId), "Interact", "_core", "interact_persist.json");
        }
        else
        {
            var presets = Path.Combine(paths.CorePresets(coreId), "Interact");
            menuPath = Resolve(presets, preset);
            valuesPath = Resolve(Path.Combine(paths.CoreSettings(coreId), "Interact"), preset);
        }

        var menu = await PocketJson.ReadNodeAsync(menuPath, cancellationToken).ConfigureAwait(false);
        var variables = (menu?["interact"]?["variables"] as JsonArray ?? [])
            .OfType<JsonObject>()
            .Select(ToVariable)
            .OfType<InteractVariable>()
            .ToArray();

        var values = await PocketJson.ReadNodeAsync(valuesPath, cancellationToken).ConfigureAwait(false);
        var saved = new Dictionary<long, JsonObject>();
        foreach (var item in (values?["interact_persist"]?["variables"] as JsonArray ?? []).OfType<JsonObject>())
        {
            if (TryGetNumber(item["id"], out var id))
            {
                saved[id] = (JsonObject)item.DeepClone();
            }
        }

        return new CoreSettings(valuesPath, variables, saved);
    }

    /// <summary>The saved value, or the default when nothing is saved</summary>
    public long GetValue(InteractVariable variable)
    {
        return _saved.TryGetValue(variable.Id, out var item) && TryGetNumber(item["val"], out var value, variable.WritesHex && variable.Type == InteractType.Slider) ? value : variable.DefaultValue;
    }

    public bool HasSavedValue(InteractVariable variable) => _saved.ContainsKey(variable.Id);

    /// <summary>Changes a value</summary>
    /// <param name="value">0 or 1 for check and radio buttons or index for lists</param>
    /// <exception cref="InvalidOperationException">The variable can't be changed</exception>
    /// <exception cref="ArgumentOutOfRangeException">The value isn't allowed</exception>
    public void SetValue(InteractVariable variable, long value)
    {
        if (!variable.IsEditable)
        {
            throw new InvalidOperationException($"{variable.Name} can't be changed.");
        }

        switch (variable.Type)
        {
            case InteractType.List when value < 0 || value >= variable.Options.Count:
            case InteractType.Slider when variable.Slider is { } range && (value < range.Min || value > range.Max):
                throw new ArgumentOutOfRangeException(nameof(value), value, $"{variable.Name} doesn't allow {value}.");
            case InteractType.Check or InteractType.Radio:
                value = value != 0 ? 1 : 0;
                break;
        }

        if (variable.Type == InteractType.Radio && value == 1)
        {
            foreach (var other in Variables.Where(v => v.Type == InteractType.Radio && v.Group == variable.Group && v.Id != variable.Id))
            {
                Store(other, 0);
            }
        }

        Store(variable, value);
    }

    public void ResetAll() => _saved.Clear();

    /// <exception cref="IOException">The card can't be written</exception>
    /// <exception cref="UnauthorizedAccessException">The card can't be written</exception>
    public Task SaveAsync(CancellationToken cancellationToken = default)
    {
        var file = new JsonObject
        {
            ["interact_persist"] = new JsonObject
            {
                ["magic"] = Magic,
                ["variables"] = new JsonArray(_saved.Values.Select(item => (JsonNode)item.DeepClone()).ToArray()),
            },
        };

        return PocketJson.WriteFileAsync(ValuesPath, file, cancellationToken);
    }

    private void Store(InteractVariable variable, long value)
    {
        JsonNode val = variable.WritesHex && variable.Type == InteractType.Slider
            ? JsonValue.Create("0x" + ((ushort)value).ToString("X", CultureInfo.InvariantCulture))
            : JsonValue.Create(value);

        _saved[variable.Id] = new JsonObject
        {
            ["id"] = variable.Id,
            ["type"] = TypeName(variable.Type),
            ["val"] = val,
        };
    }

    private static InteractVariable? ToVariable(JsonObject item)
    {
        if (!TryGetNumber(item["id"], out var id))
        {
            return null;
        }

        var type = (string?)item["type"] switch
        {
            "radio" => InteractType.Radio,
            "check" => InteractType.Check,
            "slider_u32" => InteractType.Slider,
            "list" => InteractType.List,
            "number_u32" => InteractType.Number,
            "action" => InteractType.Action,
            _ => InteractType.Unknown,
        };

        var hex = item["defaultval"]?.GetValueKind() == JsonValueKind.String;
        TryGetNumber(item["defaultval"], out var defaultValue, hex && type == InteractType.Slider);

        var options = (item["options"] as JsonArray ?? [])
            .OfType<JsonObject>()
            .Select(option => new InteractOption(TryGetNumber(option["value"], out var v) ? v : 0, (string?)option["name"] ?? "?"))
            .ToArray();

        SliderRange? slider = null;
        if (item["graphical"] is JsonObject graphical)
        {
            slider = new SliderRange(Number(graphical["min"]), Number(graphical["max"]), Math.Max(1, Number(graphical["adjust_small"])),
                Math.Max(1, Number(graphical["adjust_large"])), graphical["signed"]?.GetValueKind() == JsonValueKind.True);
        }

        return new InteractVariable(id, (string?)item["name"] ?? $"#{id}", type, item["persist"]?.GetValueKind() == JsonValueKind.True,
            defaultValue, hex, TryGetNumber(item["group"], out var group) ? group : null, options, slider);
    }

    private static long Number(JsonNode? node) => TryGetNumber(node, out var value) ? value : 0;

    private static bool TryGetNumber(JsonNode? node, out long value, bool signed16 = false)
    {
        value = 0;
        if (node is not JsonValue json)
        {
            return false;
        }

        switch (json.GetValueKind())
        {
            case JsonValueKind.Number:
                value = json.TryGetValue<long>(out var number) ? number : (long)json.GetValue<double>();
                return true;
            case JsonValueKind.True:
                value = 1;
                return true;
            case JsonValueKind.False:
                return true;
            case JsonValueKind.String:
                var text = json.GetValue<string>();
                if (!PocketNumberConverter.TryParse(text, out value))
                {
                    return false;
                }

                if (signed16 && text.Trim().StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                {
                    value = (short)(ushort)value;
                }

                return true;
            default:
                return false;
        }
    }

    private static string TypeName(InteractType type) => type switch
    {
        InteractType.Radio => "radio",
        InteractType.Check => "check",
        InteractType.Slider => "slider_u32",
        InteractType.List => "list",
        InteractType.Number => "number_u32",
        _ => "action",
    };

    private static string Resolve(string folder, string relativePath)
    {
        var full = Path.GetFullPath(Path.Combine(folder, relativePath.Replace('/', Path.DirectorySeparatorChar)));
        if (!full.StartsWith(Path.GetFullPath(folder) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException($"'{relativePath}' is outside of {folder}.", nameof(relativePath));
        }

        return full;
    }
}

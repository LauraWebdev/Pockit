using Pockit.Core.Json;
using Pockit.Core.Storage;

namespace Pockit.Core.Cores;

public enum PocketButton
{
    Unknown,
    A,
    B,
    X,
    Y,
    L,
    R,
    Start,
    Select,
}

/// <param name="Name">Mapping, eg: <c>Jump</c></param>
public sealed record InputMapping(PocketButton Button, string Name);

/// <summary>The button labels of a core from <c>Cores/{id}/input.json</c> or a preset in <c>Presets/{id}/Input</c></summary>
public static class CoreInputs
{
    public static IReadOnlyList<string> ListPresets(PocketPaths paths, string coreId)
    {
        var folder = Path.Combine(paths.CorePresets(coreId), "Input");
        return Directory.Exists(folder)
            ? Directory.EnumerateFiles(folder, "*.json", SearchOption.AllDirectories)
                .Select(file => Path.GetRelativePath(folder, file).Replace('\\', '/'))
                .Order(StringComparer.OrdinalIgnoreCase)
                .ToArray()
            : [];
    }

    /// <summary>Loading the mappings/summary>
    /// <param name="preset">A path from <see cref="ListPresets"/>, or <see langword="null"/></param>
    /// <returns>The mappings in Pocket button order, empty when the core has none</returns>
    /// <exception cref="InvalidDataException">The file isn't valid</exception>
    public static async Task<IReadOnlyList<InputMapping>> LoadAsync(PocketPaths paths, string coreId, string? preset = null, CancellationToken cancellationToken = default)
    {
        var path = preset is null ? Path.Combine(paths.Core(coreId), "input.json") : paths.Resolve(Path.Combine("Presets", coreId, "Input", preset));

        var file = await PocketJson.ReadFileAsync<InputFile>(path, cancellationToken).ConfigureAwait(false);
        var mappings = file?.Input?.Controllers?.FirstOrDefault()?.Mappings ?? [];

        return mappings
            .Where(m => !string.IsNullOrWhiteSpace(m.Name))
            .Select(m => new InputMapping(ToButton(m.Key), m.Name!))
            .Where(m => m.Button != PocketButton.Unknown)
            .OrderBy(m => m.Button)
            .ToArray();
    }

    private static PocketButton ToButton(string? key) => key switch
    {
        "pad_btn_a" => PocketButton.A,
        "pad_btn_b" => PocketButton.B,
        "pad_btn_x" => PocketButton.X,
        "pad_btn_y" => PocketButton.Y,
        "pad_trig_l" => PocketButton.L,
        "pad_trig_r" => PocketButton.R,
        "pad_btn_start" => PocketButton.Start,
        "pad_btn_select" => PocketButton.Select,
        _ => PocketButton.Unknown,
    };

    private sealed record InputFile(InputContent? Input);

    private sealed record InputContent(IReadOnlyList<Controller>? Controllers);

    private sealed record Controller(IReadOnlyList<Mapping>? Mappings);

    private sealed record Mapping(string? Name, string? Key);
}

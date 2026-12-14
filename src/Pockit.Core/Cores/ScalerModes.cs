using System.Text.Json.Nodes;
using Pockit.Core.Json;
using Pockit.Core.Storage;

namespace Pockit.Core.Cores;

/// <summary>A video mode a core uses</summary>
/// <param name="Width">The pixels the core sends</param>
/// <param name="AspectWidth">The aspect ratio, eg: 8:7</param>
public sealed record ScalerMode(int Width, int Height, int AspectWidth, int AspectHeight, int Rotation = 0)
{
    /// <exception cref="InvalidDataException">The file isn't valid</exception>
    /// <exception cref="IOException">The card can't be read</exception>
    /// <exception cref="UnauthorizedAccessException">The card can't be read</exception>
    public static async Task<IReadOnlyList<ScalerMode>> LoadAsync(PocketPaths paths, string coreId, CancellationToken cancellationToken = default)
    {
        var path = Path.Combine(paths.Core(coreId), "video.json");
        var root = await PocketJson.ReadNodeAsync(path, cancellationToken).ConfigureAwait(false);
        return (root?["video"]?["scaler_modes"] as JsonArray ?? [])
            .OfType<JsonObject>()
            .Select(mode => new ScalerMode(
                Number(mode["width"]), Number(mode["height"]), Number(mode["aspect_w"]), Number(mode["aspect_h"]), Number(mode["rotation"])))
            .Where(mode => mode is { Width: > 0, Height: > 0, AspectWidth: > 0, AspectHeight: > 0 })
            .ToList();
    }

    private static int Number(JsonNode? node)
    {
        var text = node?.GetValueKind() == System.Text.Json.JsonValueKind.String ? node.GetValue<string>() : node?.ToJsonString();
        return PocketNumberConverter.TryParse(text, out var value) && value is > 0 and <= int.MaxValue ? (int)value : 0;
    }
}

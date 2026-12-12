namespace Pockit.Core.Palettes;

public readonly record struct ScenePixel(PaletteLayer Layer, byte Shade);

/// <summary>The preview scene</summary>
/// <remarks>Captured from the game's ROM with a different color per layer</remarks>
public static class PaletteScene
{
    public const int Width = 160;
    public const int Height = 144;

    /// <summary>Where the window layer starts</summary>
    public const int WindowLeft = 144;

    private static readonly Lazy<ScenePixel[]> Scene = new(Load);

    public static ReadOnlySpan<ScenePixel> Pixels => Scene.Value;

    public static ScenePixel At(int x, int y) => Scene.Value[y * Width + x];

    private static ScenePixel[] Load()
    {
        using var stream = typeof(PaletteScene).Assembly.GetManifestResourceStream("Pockit.Core.Palettes.PaletteScene.bin")
            ?? throw new InvalidOperationException("The palette scene is missing from the assembly");
        
        // The scene is packed as two 4-bit pixels per byte
        // Even pixels use the high nibble; odd pixels use the low nibble.
        // Each nibble stores the layer in its upper two bits and the shade in its lower two bits.
        
        var data = new byte[Width * Height / 2];
        stream.ReadExactly(data);

        var pixels = new ScenePixel[Width * Height];
        for (var i = 0; i < pixels.Length; i++)
        {
            var value = i % 2 == 0 ? data[i / 2] >> 4 : data[i / 2] & 0x0F;
            pixels[i] = new ScenePixel((PaletteLayer)(value / 4), (byte)(value % 4));
        }

        return pixels;
    }
}

using Pockit.Core.Palettes;

namespace Pockit.Core.Tests.Palettes;

public sealed class PaletteSceneTests
{
    /// <summary>Where the window layer starts</summary>
    private const int WindowLeft = 144;

    [Fact]
    public void Scene_HasAPixelForTheWholeScreen()
    {
        Assert.Equal(PaletteScene.Width * PaletteScene.Height, PaletteScene.Pixels.Length);
    }

    [Fact]
    public void EveryLayerIsShown()
    {
        var used = PaletteScene.Pixels.ToArray().Select(p => p.Layer).ToHashSet();

        Assert.Equal(GbPalette.Layers.ToHashSet(), used);
    }

    [Fact]
    public void EveryShadeOfTheWindowIsShown()
    {
        var used = PaletteScene.Pixels.ToArray().ToHashSet();

        for (byte shade = 0; shade < PaletteShades.Count; shade++)
        {
            Assert.Contains(new ScenePixel(PaletteLayer.Window, shade), used);
        }
    }

    [Fact]
    public void OnlyTheHeightMeterIsTheWindowLayer()
    {
        var pixels = PaletteScene.Pixels;
        for (var y = 0; y < PaletteScene.Height; y++)
        {
            for (var x = 0; x < PaletteScene.Width; x++)
            {
                var layer = pixels[y * PaletteScene.Width + x].Layer;
                if (x < WindowLeft)
                {
                    Assert.NotEqual(PaletteLayer.Window, layer);
                }
                else if (layer is not (PaletteLayer.Sprites1 or PaletteLayer.Sprites2))
                {
                    Assert.Equal(PaletteLayer.Window, layer);
                }
            }
        }
    }
}

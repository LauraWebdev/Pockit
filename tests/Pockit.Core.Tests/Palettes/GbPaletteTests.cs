using Pockit.Core.Palettes;

namespace Pockit.Core.Tests.Palettes;

public sealed class GbPaletteTests
{
    /// <summary>Analogue Blue.pal from the openfpga-palettes repo</summary>
    public static readonly byte[] AnalogueBlue = Convert.FromHexString(
        "0000005251" + "8c8c8edeffffff" + "000000943839ff8684ffffff" + "0000005251" + "8c8c8edeffffff" + "0000005251" + "8c8c8edeffffff" + "ffffff" + "8141504742");

    /// <summary>Analogue Blue.gbp of the same repo</summary>
    private static readonly byte[] AnalogueBlueGbp = Convert.FromHexString("ffffff8c8ede52518c00000000000000");

    [Fact]
    public void Read_StoresTheDarkestShadeFirst()
    {
        var palette = GbPalette.Read(AnalogueBlue);

        Assert.Equal(new PaletteShades(RgbColor.White, new(0x8C, 0x8E, 0xDE), new(0x52, 0x51, 0x8C), RgbColor.Black), palette.Background);
        Assert.Equal(new PaletteShades(RgbColor.White, new(0xFF, 0x86, 0x84), new(0x94, 0x38, 0x39), RgbColor.Black), palette.Sprites1);
        Assert.Equal(palette.Background, palette.Sprites2);
        Assert.Equal(palette.Background, palette.Window);
        Assert.Equal(RgbColor.White, palette.ScreenOff);
    }

    [Fact]
    public void ToBytes_WritesTheSameFile()
    {
        Assert.Equal(AnalogueBlue, GbPalette.Read(AnalogueBlue).ToBytes());
        Assert.Equal(GbPalette.FileLength, GbPalette.Classic.ToBytes().Length);
    }

    [Fact]
    public void ToGbpBytes_MatchesTheGbpOfTheRepo()
    {
        Assert.Equal(AnalogueBlueGbp, GbPalette.Read(AnalogueBlue).ToGbpBytes());
    }

    [Theory]
    [InlineData(55)]
    [InlineData(57)]
    public void Read_RejectsOtherLengths(int length)
    {
        Assert.Throws<InvalidDataException>(() => GbPalette.Read(new byte[length]));
    }

    [Fact]
    public void Read_RejectsAMissingFooter()
    {
        var data = AnalogueBlue.ToArray();
        data[^1] = (byte)'X';

        Assert.Throws<InvalidDataException>(() => GbPalette.Read(data));
    }

    [Fact]
    public void SetCount_CountsDifferentLayers()
    {
        var palette = GbPalette.Read(AnalogueBlue);

        Assert.Equal(2, palette.SetCount);
        Assert.False(palette.IsSingleSet);
        Assert.True(GbPalette.Classic.IsSingleSet);
        Assert.Equal(1, GbPalette.Classic.SetCount);
    }

    [Fact]
    public void With_ChangesOneLayer()
    {
        var palette = GbPalette.Classic.With(PaletteLayer.Window, GbPalette.Grays.Background);

        Assert.Equal(GbPalette.Grays.Background, palette[PaletteLayer.Window]);
        Assert.Equal(GbPalette.Classic.Background, palette[PaletteLayer.Sprites2]);
    }

    [Fact]
    public void Shades_WithAndReversed()
    {
        var shades = GbPalette.Grays.Background.With(1, new RgbColor(1, 2, 3));

        Assert.Equal(new RgbColor(1, 2, 3), shades[1]);
        Assert.Equal(RgbColor.White, shades.Reversed().Darkest);
        Assert.Equal(new RgbColor(1, 2, 3), shades.Reversed()[2]);
        Assert.Throws<ArgumentOutOfRangeException>(() => shades[4]);
    }

    [Theory]
    [InlineData("#8bac0f", 0x8B, 0xAC, 0x0F)]
    [InlineData("8BAC0F", 0x8B, 0xAC, 0x0F)]
    [InlineData(" #fff ", 0xFF, 0xFF, 0xFF)]
    public void Color_ParsesHex(string text, byte r, byte g, byte b)
    {
        Assert.True(RgbColor.TryParse(text, out var color));
        Assert.Equal(new RgbColor(r, g, b), color);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("#12345")]
    [InlineData("#GGGGGG")]
    [InlineData("#1234567")]
    public void Color_RejectsOtherText(string? text)
    {
        Assert.False(RgbColor.TryParse(text, out _));
    }

    [Fact]
    public void Color_HexIsUppercase()
    {
        Assert.Equal("#8BAC0F", new RgbColor(0x8B, 0xAC, 0x0F).Hex);
    }
}

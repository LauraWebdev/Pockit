using System.Text;
using Pockit.Core.Palettes;

namespace Pockit.Core.Tests.Palettes;

public sealed class PaletteShareCodeTests
{
    [Fact]
    public void Create_MatchesPocketSync()
    {
        var code = PaletteShareCode.Create(GbPalette.Read(GbPaletteTests.AnalogueBlue), "Analogue Palettes/Analogue Blue.pal");

        Assert.Equal(Convert.ToHexStringLower(GbPaletteTests.AnalogueBlue) + Convert.ToBase64String("/Analogue Palettes/Analogue Blue.pal"u8.ToArray()), code);
    }

    [Fact]
    public void TryParse_ReadsColorsAndName()
    {
        var code = PaletteShareCode.Create(GbPalette.Classic, "Classic/DMG Classic.pal");

        var shared = PaletteShareCode.TryParse(code);

        Assert.NotNull(shared);
        Assert.Equal(GbPalette.Classic, shared.Palette);
        Assert.Equal("DMG Classic", shared.Name);
    }

    [Fact]
    public void TryParse_IgnoresLineBreaksAndSpaces()
    {
        var code = PaletteShareCode.Create(GbPalette.Grays, "Grays.pal");

        var shared = PaletteShareCode.TryParse("  " + code[..40] + "\r\n" + code[40..] + " ");

        Assert.Equal("Grays", shared?.Name);
    }

    [Fact]
    public void TryParse_WorksWithoutAName()
    {
        var shared = PaletteShareCode.TryParse(Convert.ToHexStringLower(GbPalette.Grays.ToBytes()));

        Assert.Equal(GbPalette.Grays, shared?.Palette);
        Assert.Null(shared?.Name);
    }

    [Fact]
    public void NonAsciiNames_SurviveTheRoundTrip()
    {
        Assert.Equal("Café", PaletteShareCode.TryParse(PaletteShareCode.Create(GbPalette.Grays, "Café.pal"))?.Name);
        Assert.Equal("緑", PaletteShareCode.TryParse(PaletteShareCode.Create(GbPalette.Grays, "緑.pal"))?.Name);
    }

    [Fact]
    public void Latin1Names_FromPocketSyncAreRead()
    {
        var code = Convert.ToHexStringLower(GbPalette.Grays.ToBytes()) + Convert.ToBase64String(Encoding.Latin1.GetBytes("/Café.pal"));

        Assert.Equal("Café", PaletteShareCode.TryParse(code)?.Name);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("hello")]
    [InlineData("0000")]
    public void TryParse_RejectsOtherText(string? text)
    {
        Assert.Null(PaletteShareCode.TryParse(text));
    }

    [Fact]
    public void TryParse_RejectsAWrongFooter()
    {
        var bytes = GbPalette.Grays.ToBytes();
        bytes[^1] = 0;

        Assert.Null(PaletteShareCode.TryParse(Convert.ToHexStringLower(bytes)));
    }

    [Fact]
    public void TryParse_DropsNamesThatCantBeFileNames()
    {
        var code = Convert.ToHexStringLower(GbPalette.Grays.ToBytes()) + Convert.ToBase64String("/a:b?.pal"u8.ToArray());

        var shared = PaletteShareCode.TryParse(code);

        Assert.NotNull(shared);
        Assert.Null(shared.Name);
    }
}

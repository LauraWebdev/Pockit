using System.Text;
using Pockit.Core.Text;

namespace Pockit.Core.Tests.Text;

public sealed class PocketTextTests
{
    [Fact]
    public void DecodeField_IgnoresPaddingAndSpaces()
    {
        Assert.Equal("Tetris", PocketText.DecodeField([0, .. "  Tetris"u8, 0, 0, 0]));
        Assert.Equal(string.Empty, PocketText.DecodeField(new byte[32]));
    }

    [Fact]
    public void DecodeField_ReadsUtf8()
    {
        Assert.Equal("Pokémon", PocketText.DecodeField(Encoding.UTF8.GetBytes("Pokémon")));
    }

    [Fact]
    public void DecodeField_FallsBackToCodePage437()
    {
        Assert.Equal("Pokémon", PocketText.DecodeField([.. "Pok"u8, 0x82, .. "mon"u8]));
    }

    [Fact]
    public void DecodeField_ComposesAccents()
    {
        var decomposed = Encoding.UTF8.GetBytes("Pokémon");

        Assert.Equal("Pokémon", PocketText.DecodeField(decomposed));
    }

    [Theory]
    [InlineData("Tetris.gb", "Tetris")]
    [InlineData("Donkey Kong Country (Europe) (En,Fr,De,Es,It).gba", "Donkey Kong Country (Europe) (En,Fr,De,Es,It)")]
    [InlineData("polishedcrystal-3.2.3.gbc", "polishedcrystal-3.2.3")]
    [InlineData("Wario Land II", "Wario Land II")]
    public void GameName_DropsTheFileExtension(string fileName, string expected)
    {
        Assert.Equal(expected, PocketText.GameName(fileName));
    }
}

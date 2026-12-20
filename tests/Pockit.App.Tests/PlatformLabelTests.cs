using Pockit.App.ViewModels;

namespace Pockit.App.Tests;

public sealed class PlatformLabelTests
{
    [Theory]
    [InlineData("Game Boy", "gb", "Game Boy")]
    [InlineData("", "gb", "gb")]
    [InlineData(null, null, PlatformLabel.Unknown)]
    [InlineData(" ", "", PlatformLabel.Unknown)]
    public void Of_UsesTheNameThenTheId(string? name, string? id, string expected) => Assert.Equal(expected, PlatformLabel.Of(name, id));

    [Fact]
    public void Order_PutsUnknownLast()
    {
        string[] labels = [PlatformLabel.Unknown, "Super Nintendo", "gbc", "Game Boy", "game boy"];

        Assert.Equal(["Game Boy", "gbc", "Super Nintendo", PlatformLabel.Unknown], PlatformLabel.Order(labels));
    }
}

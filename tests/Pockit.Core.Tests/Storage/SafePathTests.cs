using Pockit.Core.Storage;

namespace Pockit.Core.Tests.Storage;

public class SafePathTests
{
    private static readonly string Folder = Path.Combine(Path.GetTempPath(), "card", "Presets");

    [Theory]
    [InlineData("Input/Default.json")]
    [InlineData(@"Input\Default.json")]
    [InlineData("Input/../Input/Default.json")]
    public void Combine_JoinsPathsBelowTheFolder(string relativePath)
    {
        Assert.Equal(Path.Combine(Folder, "Input", "Default.json"), SafePath.Combine(Folder, relativePath));
    }

    [Theory]
    [InlineData("")]
    [InlineData(".")]
    [InlineData("..")]
    [InlineData("../Settings/a.json")]
    [InlineData(@"..\Settings\a.json")]
    [InlineData("../Presets2/a.json")]
    public void Combine_RefusesPathsOutsideTheFolder(string relativePath)
    {
        Assert.Throws<ArgumentException>(() => SafePath.Combine(Folder, relativePath));
    }

    [Fact]
    public void Combine_RefusesRootedPaths()
    {
        Assert.Throws<ArgumentException>(() => SafePath.Combine(Folder, Path.Combine(Path.GetTempPath(), "other.json")));
    }

    [Fact]
    public void IsInside_WorksForADriveRoot()
    {
        var root = Path.GetPathRoot(Folder)!;

        Assert.True(SafePath.IsInside(root, Folder));
        Assert.False(SafePath.IsInside(root, root));
    }

    [Fact]
    public void IsInside_IgnoresTheCase()
    {
        Assert.True(SafePath.IsInside(Folder, Path.Combine(Folder.ToUpperInvariant(), "a.json")));
    }
}

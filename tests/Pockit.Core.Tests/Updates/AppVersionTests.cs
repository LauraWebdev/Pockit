using Pockit.Core.Updates;

namespace Pockit.Core.Tests.Updates;

public sealed class AppVersionTests
{
    [Theory]
    [InlineData("v1.2.3", "1.2.3")]
    [InlineData("1.2.3-beta.1", "1.2.3-beta.1")]
    [InlineData("1.2.3+446055b", "1.2.3")]
    public void Parse_ReadsTagsAndAssemblyVersions(string text, string expected)
    {
        Assert.True(AppVersion.TryParse(text, out var version));
        Assert.Equal(expected, version.ToString());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("1.2")]
    [InlineData("nightly")]
    public void Parse_RefusesOtherText(string? text) => Assert.False(AppVersion.TryParse(text, out _));

    [Fact]
    public void Order_FollowsSemVer()
    {
        string[] ordered = ["1.0.0-alpha", "1.0.0-beta.2", "1.0.0-beta.11", "1.0.0", "1.2.0", "1.10.0"];

        var versions = ordered.Reverse().Select(text => AppVersion.TryParse(text, out var version) ? version : null).Order();

        Assert.Equal(ordered, versions.Select(v => v!.ToString()));
    }
}

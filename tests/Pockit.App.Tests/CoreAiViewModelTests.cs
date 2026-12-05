using Pockit.App.ViewModels;
using Pockit.Core.Cores;

namespace Pockit.App.Tests;

public sealed class CoreAiViewModelTests
{
    private static CoreAiViewModel Scored(double score) => new(new CoreAiReport(score, null, []), []);

    [Theory]
    [InlineData(0.0, null)]
    [InlineData(0.013157895, "Likely AI (1%)")]
    [InlineData(0.004, "Likely AI (1%)")]
    [InlineData(0.5, "Likely AI (50%)")]
    [InlineData(0.996, "Likely AI (99%)")]
    [InlineData(1.0, "AI used")]
    public void Tag_NamesTheLikelihood(double score, string? tag)
    {
        Assert.Equal(tag, Scored(score).Tag?.Text);
    }

    [Fact]
    public void DeclaredTools_MarkACoreAsAiUsed_EvenBeforeTheReportKnowsIt()
    {
        var ai = new CoreAiViewModel(null, ["Claude Code"]);

        Assert.Equal(AiUse.Used, ai.Use);
        Assert.Equal("AI used", ai.Tag?.Text);
        Assert.True(ai.Tag!.IsCritical);
        Assert.Equal("100%", ai.PercentText);
    }

    [Fact]
    public void Filter_ShowsUncheckedCoresOnlyWithAny()
    {
        Assert.Equal([true, false, false, false], AiFilterOption.All.Select(o => o.Matches(AiUse.Unknown)));
        Assert.Equal([true, false, true, false], AiFilterOption.All.Select(o => o.Matches(AiUse.Likely)));
    }
}

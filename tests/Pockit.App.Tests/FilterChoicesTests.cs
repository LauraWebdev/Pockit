using System.Collections.ObjectModel;
using Pockit.App.ViewModels;

namespace Pockit.App.Tests;

public class FilterChoicesTests
{
    private readonly ObservableCollection<string> _choices = ["All", "Old"];

    [Fact]
    public void Refill_ReplacesTheChoices()
    {
        FilterChoices.Refill(_choices, "All", ["Console", "Handheld"], null);

        Assert.Equal(["All", "Console", "Handheld"], _choices);
    }

    [Theory]
    [InlineData("Handheld", "Handheld")]
    [InlineData("handheld", "Handheld")]
    [InlineData("Old", "All")]
    [InlineData(null, "All")]
    public void Refill_KeepsTheSelectionWhenItsStillThere(string? selected, string expected) =>
        Assert.Equal(expected, FilterChoices.Refill(_choices, "All", ["Console", "Handheld"], selected));

    [Fact]
    public void ByName_SortsAndDropsDuplicates() =>
        Assert.Equal(["Arcade", "Console"], FilterChoices.ByName(["Console", "Arcade", "console"]));
}

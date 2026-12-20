using System.Globalization;
using Pockit.App.ViewModels;

namespace Pockit.App.Tests;

public sealed class StaleListViewModelTests
{
    private static readonly DateTimeOffset FetchedAt = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    private int _checks;

    private StaleListViewModel Create() => new("Analogue", () =>
    {
        _checks++;
        return Task.CompletedTask;
    });

    [Fact]
    public void Update_OpensForAListFromTheCache()
    {
        var stale = Create();

        stale.Update(true, FetchedAt);

        Assert.True(stale.IsOpen);
        Assert.Equal($"Showing the list from {FetchedAt.ToLocalTime().ToString("g", CultureInfo.CurrentCulture)}", stale.Title);
        Assert.Equal("Pockit couldn't reach Analogue. Newer entries may be missing.", stale.Message);
    }

    [Fact]
    public void Update_ClosesForAFreshList()
    {
        var stale = Create();
        stale.Update(true, FetchedAt);

        stale.Update(false, FetchedAt.AddDays(1));

        Assert.False(stale.IsOpen);
    }

    [Fact]
    public async Task CheckAgain_LoadsTheListAgain()
    {
        var stale = Create();

        await stale.CheckAgainCommand.ExecuteAsync(null);

        Assert.Equal(1, _checks);
    }
}

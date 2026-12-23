using Pockit.App.ViewModels;

namespace Pockit.App.Tests;

public sealed class UpdateViewModelTests : IDisposable
{
    private readonly UpdateTestEnvironment _env = new();

    private UpdateViewModel Vm => _env.Updates;

    public void Dispose() => _env.Dispose();

    [Fact]
    public async Task Check_ShowsTheNewVersion()
    {
        await Vm.CheckInBackgroundAsync();

        Assert.Equal("Pockit 1.1.0 is available", Vm.Title);
        Assert.Equal(["New", "Pockit updates itself", "Faster lists"], Vm.Notes.Select(n => n.Text));
        Assert.True(Vm.ShowUpdate);
    }

    [Fact]
    public async Task Check_WithoutANewVersion_SaysWhenItWasChecked()
    {
        _env.LatestTag = "v1.0.0";

        await Vm.CheckCommand.ExecuteAsync(null);

        Assert.Equal("Pockit 1.0.0 is up to date", Vm.Title);
        Assert.StartsWith("Checked today at ", Vm.Description);
        Assert.False(Vm.HasUpdate);
    }

    [Fact]
    public async Task Offline_OnlyTheManualCheckShowsAnError()
    {
        _env.IsOnline = false;

        await Vm.CheckInBackgroundAsync();
        Assert.False(Vm.IsErrorOpen);

        await Vm.CheckCommand.ExecuteAsync(null);
        Assert.True(Vm.IsErrorOpen);

        _env.IsOnline = true;
        await Vm.RetryCommand.ExecuteAsync(null);
        Assert.False(Vm.IsErrorOpen);
        Assert.True(Vm.HasUpdate);
    }
}

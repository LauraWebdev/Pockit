using Pockit.App.ViewModels;
using Pockit.Core.Platforms;
using Pockit.Core.Storage;

namespace Pockit.App.Tests;

public sealed class UnsavedChangesTests : IDisposable
{
    private readonly CoresTestEnvironment _env = new();
    private readonly List<string> _asked = [];

    public void Dispose() => _env.Dispose();

    private async Task<(MainViewModel Main, PlatformDetailViewModel Detail)> EditAsync(LeaveChoice choice)
    {
        var main = new MainViewModel(
            new PocketFolderCheck(_env.Paths.Root, PocketFolderProblem.None, new DeviceInfo(null, null, new FirmwareVersion(2, 5), null)),
            _env.Settings, new FirmwareViewModel(), _env.CreateCores(), _env.CreatePlatforms(), _env.CreatePalettes(), _env.CreateScreenshots(), _env.CreateCamera(), _env.CreateSaves())
        {
            AskToLeave = page =>
            {
                _asked.Add(page);
                return Task.FromResult(choice);
            },
        };
        await main.Platforms.EnsureLoadedAsync();
        var detail = new PlatformDetailViewModel(main.Platforms, main.Platforms.Platforms.Single(p => p.Id == "snes"));
        await detail.LoadAsync();
        main.OpenSubPage("Super Nintendo", detail);
        detail.Name = "Super Famicom";
        return (main, detail);
    }

    private async Task<string?> SavedNameAsync() => (await PlatformInfo.LoadAsync(_env.Paths, "snes"))?.Name;

    [Fact]
    public async Task Leaving_Save_SavesAndLeaves()
    {
        var (main, detail) = await EditAsync(LeaveChoice.Save);

        Assert.True(await main.NavigateAsync("Cores"));

        Assert.Equal(["Super Nintendo"], _asked);
        Assert.False(detail.IsDirty);
        Assert.Equal("Super Famicom", await SavedNameAsync());
        Assert.Same(main.Cores, main.CurrentPage);
    }

    [Fact]
    public async Task Leaving_DontSave_DiscardsAndLeaves()
    {
        var (main, detail) = await EditAsync(LeaveChoice.DontSave);

        Assert.True(await main.GoBackToAsync(0));

        Assert.False(detail.IsDirty);
        Assert.Equal("Super Nintendo", await SavedNameAsync());
        Assert.Same(main.Platforms, main.CurrentPage);
    }

    [Fact]
    public async Task Leaving_Cancel_StaysWithTheChanges()
    {
        var (main, detail) = await EditAsync(LeaveChoice.Cancel);

        Assert.False(await main.NavigateAsync("Cores"));
        Assert.False(await main.GoBackToAsync(0));
        var raised = 0;
        main.BackToStartRequested += (_, _) => raised++;
        await main.BackToStartCommand.ExecuteAsync(null);

        Assert.Equal(0, raised);
        Assert.Equal(3, _asked.Count);
        Assert.Same(detail, main.CurrentPage);
        Assert.Equal("Super Famicom", detail.Name);
        Assert.Equal(["Platforms", "Super Nintendo"], main.Breadcrumbs);
    }

    [Fact]
    public async Task Leaving_Save_StaysWhenTheChangesCantBeSaved()
    {
        var (main, detail) = await EditAsync(LeaveChoice.Save);
        detail.Year = "19";

        Assert.False(await main.NavigateAsync("Cores"));
        Assert.Same(detail, main.CurrentPage);
    }

    [Fact]
    public async Task Leaving_WithoutChanges_DoesNotAsk()
    {
        var (main, detail) = await EditAsync(LeaveChoice.Cancel);
        detail.DiscardCommand.Execute(null);

        Assert.True(await main.NavigateAsync("Cores"));
        Assert.Empty(_asked);
    }
}

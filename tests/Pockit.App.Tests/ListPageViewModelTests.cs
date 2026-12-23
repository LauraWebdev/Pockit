using Avalonia.Headless.XUnit;
using Pockit.App.ViewModels;
using Pockit.App.Views;
using static Pockit.App.Tests.Headless;

namespace Pockit.App.Tests;

public sealed class ListPageViewModelTests : IDisposable
{
    private readonly CoresTestEnvironment _env = new();
    private readonly string _pulledOut;

    public ListPageViewModelTests() => _pulledOut = _env.Paths.Root.TrimEnd('\\', '/') + "-pulled-out";

    public void Dispose()
    {
        InsertCard();
        _env.Dispose();
    }

    private void PullOutCard() => Directory.Move(_env.Paths.Root, _pulledOut);

    private void InsertCard()
    {
        if (Directory.Exists(_pulledOut))
        {
            Directory.Move(_pulledOut, _env.Paths.Root);
        }
    }

    private ListPageViewModel Create(string page) => page switch
    {
        "Cores" => _env.CreateCores(),
        "Platforms" => _env.CreatePlatforms(),
        "Palettes" => _env.CreatePalettes(),
        "Screenshots" => _env.CreateScreenshots(),
        "Saves" => _env.CreateSaves().GameSaves,
        "Memories" => _env.CreateSaves().Memories,
        _ => throw new ArgumentOutOfRangeException(nameof(page), page, null),
    };

    [AvaloniaTheory]
    [InlineData("Cores")]
    [InlineData("Platforms")]
    [InlineData("Palettes")]
    [InlineData("Screenshots")]
    [InlineData("Saves")]
    [InlineData("Memories")]
    public async Task Load_WithoutTheCard_ShowsTheErrorAndNotTheEmptyState(string page)
    {
        var vm = Create(page);
        PullOutCard();

        await vm.LoadAsync();

        Assert.True(vm.IsErrorOpen);
        Assert.Equal("Can't read the card", vm.ErrorTitle);
        Assert.False(vm.IsEmpty);
        Assert.False(vm.HasItems);
        Assert.False(vm.IsSearchEmpty);

        InsertCard();
        await vm.LoadAsync();

        Assert.False(vm.IsErrorOpen);
        Assert.NotEqual(vm.IsEmpty, vm.HasItems);
    }

    [AvaloniaFact]
    public async Task Load_KeepsTheAvailableCoresWithoutTheCard()
    {
        var vm = _env.CreateCores();
        PullOutCard();

        await vm.LoadAsync();
        vm.SelectedTab = 1;

        Assert.Equal("Can't read the card", vm.ErrorTitle);
        Assert.True(vm.AvailableCount > 0);
        Assert.True(vm.HasItems);
    }

    [AvaloniaFact]
    public async Task Load_WhileLoading_ReadsAgainAfterwards()
    {
        var vm = _env.CreatePalettes();
        var first = vm.LoadAsync();
        _env.WritePalette("Late.pal", Core.Palettes.GbPalette.Classic);
        await vm.LoadAsync();

        await first;

        Assert.Contains(vm.All, i => i.Name == "Late");
    }

    [AvaloniaFact]
    public async Task SavesPage_WithoutTheCard_ShowsOnlyTheError()
    {
        var vm = _env.CreateSaves().GameSaves;
        PullOutCard();
        await vm.LoadAsync();

        var window = Show(new GameSavesView { DataContext = vm });
        await SettleAsync();
        Screenshot(window, "saves-no-card");

        var texts = VisibleTexts(window);
        Assert.Contains("Can't read the card", texts);
        Assert.DoesNotContain("No saves on this card yet", texts);
        Assert.DoesNotContain("All saves are backed up", texts);
    }
}

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FluentAvalonia.UI.Controls;
using Pockit.App.Controls;
using Pockit.App.ViewModels;
using Pockit.App.Views;
using Pockit.Core.Recents;
using Pockit.Core.Tests;

namespace Pockit.App.Tests;

public sealed class StartWindowTests : IDisposable
{
    private readonly TempDirectory _temp = new();

    public void Dispose() => _temp.Dispose();

    private async Task<(StartWindow Window, StartViewModel Vm)> ShowWithRecentsAsync(params string[] names)
    {
        var store = new RecentFolderStore(Path.Combine(_temp.Path, "recent-folders.json"));
        var now = DateTimeOffset.Now;
        var folders = names.Select((name, i) => new RecentFolder(Directory.CreateDirectory(Path.Combine(_temp.Path, name)).FullName, now.AddMinutes(-i)));
        await store.SaveAsync(new RecentFolderList(folders));

        var vm = new StartViewModel(store, TimeProvider.System);
        await vm.LoadAsync();
        var window = new StartWindow { DataContext = vm };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, vm);
    }

    private static Point CenterOf(Visual target, Visual root) =>
        target.TranslatePoint(new Point(target.Bounds.Width / 2, target.Bounds.Height / 2), root)!.Value;

    private static async Task<(ListBoxItem Item, FAMenuFlyout Flyout, FAMenuFlyoutPresenter Presenter)> RightClickRowAsync(StartWindow window, int index)
    {
        var item = window.GetVisualDescendants().OfType<ListBoxItem>().ElementAt(index);
        var point = CenterOf(item, window);

        window.MouseDown(point, MouseButton.Right);
        window.MouseUp(point, MouseButton.Right);
        Dispatcher.UIThread.RunJobs();
        await Task.Delay(50);
        Dispatcher.UIThread.RunJobs();

        var row = item.GetVisualDescendants().OfType<Grid>().First(g => g.Classes.Contains("row"));
        var flyout = Assert.IsType<FAMenuFlyout>(row.ContextFlyout);
        Assert.True(flyout.IsOpen, "The context menu did not open");
        var presenter = window.GetVisualDescendants().OfType<FAMenuFlyoutPresenter>().FirstOrDefault()
                        ?? TopLevel.GetTopLevel(window)!.GetVisualDescendants().OfType<FAMenuFlyoutPresenter>().FirstOrDefault();
        Assert.NotNull(presenter);
        return (item, flyout, presenter);
    }

    [AvaloniaFact]
    public async Task Escape_ClearsTheSearch()
    {
        var (window, vm) = await ShowWithRecentsAsync("First");
        var search = window.FindControl<TextBox>("SearchBox")!;
        vm.Query = "fir";
        search.Focus();

        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(string.Empty, vm.Query);
    }

    [AvaloniaFact]
    public async Task OpeningAMissingFolder_ShowsTheErrorAboveTheList()
    {
        var (window, vm) = await ShowWithRecentsAsync("First");
        Directory.Delete(vm.Items[0].Path);

        await vm.OpenRecentCommand.ExecuteAsync(vm.Items[0]);
        Dispatcher.UIThread.RunJobs();
        Headless.Screenshot(window, "start-error");

        var bar = window.GetVisualDescendants().OfType<StackedInfoBar>().Single(b => b.IsOpen);
        Assert.Contains("Folder not found", bar.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text));
    }

    [AvaloniaFact]
    public async Task UpdateCard_IsOnlyShownForANewVersion()
    {
        using var env = new UpdateTestEnvironment();
        var store = new RecentFolderStore(Path.Combine(_temp.Path, "recent-folders.json"));
        var window = new StartWindow { DataContext = new StartViewModel(store, TimeProvider.System) { Updates = env.Updates } };
        window.Show();
        await Headless.SettleAsync();
        var card = window.FindControl<Border>("UpdateCard")!;
        Assert.False(card.IsVisible);

        await env.Updates.CheckInBackgroundAsync();
        await Headless.SettleAsync();
        Headless.Screenshot(window, "start-update");

        Assert.True(card.IsVisible);
    }

    [AvaloniaFact]
    public async Task RightClickingARecentFolder_OpensAVisibleContextMenu()
    {
        var (window, vm) = await ShowWithRecentsAsync("First", "Second");

        var (item, _, presenter) = await RightClickRowAsync(window, 1);

        // Context menues are weird. Checking if it has a size
        Assert.True(presenter.Bounds.Width > 0 && presenter.Bounds.Height > 0, $"The context menu is {presenter.Bounds.Size}");
        var texts = presenter.GetVisualDescendants().OfType<FAMenuFlyoutItem>().Select(i => i.Text);
        Assert.Equal(["Open", "Remove from list"], texts);
        Assert.Same(vm.Items[1], item.DataContext);
    }

    [AvaloniaFact]
    public async Task RemoveFromList_InTheContextMenu_RemovesThatRow()
    {
        var (window, vm) = await ShowWithRecentsAsync("First", "Second");
        var (_, flyout, presenter) = await RightClickRowAsync(window, 1);

        var remove = presenter.GetVisualDescendants().OfType<FAMenuFlyoutItem>().Single(i => i.Text == "Remove from list");
        var host = TopLevel.GetTopLevel(remove)!;
        var point = CenterOf(remove, host);
        host.MouseDown(point, MouseButton.Left);
        host.MouseUp(point, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        await Task.Delay(50);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(["First"], vm.Items.Select(i => i.Name));
        Assert.False(flyout.IsOpen);
    }
}

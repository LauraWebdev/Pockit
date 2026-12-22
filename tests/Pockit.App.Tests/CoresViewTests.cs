using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FluentAvalonia.UI.Controls;
using FluentIcons.Avalonia;
using Pockit.App.Controls;
using Pockit.App.ViewModels;
using Pockit.Core.Cores;
using Pockit.App.Views;
using static Pockit.App.Tests.Headless;

namespace Pockit.App.Tests;

public sealed class CoresViewTests : IDisposable
{
    private readonly CoresTestEnvironment _env = new();

    public void Dispose() => _env.Dispose();

    private static List<Button> Rows(Window window) =>
        window.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("row")).ToList();

    private async Task<CoresViewModel> LoadCoresAsync()
    {
        var vm = _env.CreateCores();
        await vm.LoadAsync(refresh: false);
        return vm;
    }

    [AvaloniaFact]
    public async Task List_ShowsRowsTagsAndTheUpdateBar()
    {
        var vm = await LoadCoresAsync();

        var window = Show(new CoresView { DataContext = vm });
        Screenshot(window, "cores-installed");

        var texts = VisibleTexts(window);
        Assert.Contains("Super Nintendo", texts);
        Assert.Contains("Update 0.5.0", texts);
        Assert.Contains("Updates available", texts);
        Assert.Contains("1 update available", texts);
        Assert.Contains("Updating keeps your games, saves and settings.", texts);
        Assert.DoesNotContain(window.GetLogicalDescendants().OfType<Button>(), b => b.Classes.Contains("accent"));
    }

    [AvaloniaFact]
    public async Task Tabs_StayAboveTheScrollingList()
    {
        var vm = await LoadCoresAsync();

        var window = Show(new CoresView { DataContext = vm });

        var tabs = window.GetVisualDescendants().OfType<TabStrip>().Single();
        Assert.Null(tabs.FindAncestorOfType<ScrollViewer>());
    }

    [AvaloniaFact]
    public async Task Tabs_AreNamedWithTheirCounts()
    {
        var vm = await LoadCoresAsync();

        var window = Show(new CoresView { DataContext = vm });

        var tabs = window.GetVisualDescendants().OfType<TabStripItem>().ToList();
        Assert.Equal(["Installed (2)", "Available (2)"], tabs.Select(AutomationProperties.GetName));
        Assert.All(tabs, t => Assert.Equal(40, t.MinHeight));
    }

    [AvaloniaFact]
    public async Task List_RowsAreButtonsNamedAfterTheCore()
    {
        var vm = await LoadCoresAsync();
        vm.SelectedTab = 1;

        var window = Show(new CoresView { DataContext = vm });
        Screenshot(window, "cores-available");

        Assert.Equal(["CP System II", "Game Gear"], Rows(window).Select(AutomationProperties.GetName));
    }

    [AvaloniaFact]
    public async Task LongList_BuildsOnlyTheRowsOnScreen()
    {
        _env.ExtraLibraryCores = 450;
        var vm = await LoadCoresAsync();
        var window = Show(new CoresView { DataContext = vm }, height: 800);

        vm.SelectedTab = 1;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(452, vm.Items.OfType<CoreRowViewModel>().Count());
        Assert.InRange(Rows(window).Count, 1, 30);
    }

    [AvaloniaFact]
    public async Task LongList_LoadsPicturesOnlyForRowsOnScreen()
    {
        _env.ExtraLibraryCores = 450;
        var vm = await LoadCoresAsync();
        vm.SelectedTab = 1;
        var before = _env.Handler.TotalRequests;

        Show(new CoresView { DataContext = vm }, height: 800);
        for (var i = 0; i < 500 && _env.Handler.TotalRequests == before; i++)
        {
            await Task.Delay(10);
            Dispatcher.UIThread.RunJobs();
        }

        await SettleAsync();

        Assert.InRange(_env.Handler.TotalRequests - before, 1, 30);
    }

    [AvaloniaFact]
    public async Task InstalledDetail_HasOneAccentButtonAndAllSections()
    {
        var vm = await LoadCoresAsync();
        var detail = new CoreDetailViewModel(vm, "agg23.SNES");
        await detail.LoadAsync();

        var window = Show(new CoreDetailView { DataContext = detail }, height: 2600);
        foreach (var expander in window.GetVisualDescendants().OfType<FASettingsExpander>())
        {
            expander.IsExpanded = true;
        }

        Dispatcher.UIThread.RunJobs();
        Screenshot(window, "core-detail-installed");

        var texts = VisibleTexts(window);
        Assert.Contains("Update to v0.5.0 available", texts);
        Assert.Contains("1 required file is missing", texts);
        Assert.Contains("Required files", texts);
        Assert.Contains("0 of 1 ready", texts);
        Assert.Contains("Missing", texts);
        Assert.Contains("On the Pocket", texts);
        Assert.Contains("README", texts);
        Assert.Contains("Place your ROMs in Assets/snes/common.", texts);
        Assert.Contains("Latest", texts);
        Assert.Contains("Uninstall this core and its settings", texts);
        Assert.Single(window.GetLogicalDescendants().OfType<Button>(), b => b.Classes.Contains("accent") && b.IsEffectivelyVisible);
    }

    [AvaloniaFact]
    public async Task InstalledDetail_ResetAllIsTheLastRowOfTheCoreSettings()
    {
        var vm = await LoadCoresAsync();
        var detail = new CoreDetailViewModel(vm, "agg23.SNES");
        await detail.LoadAsync();

        var window = Show(new CoreDetailView { DataContext = detail }, height: 2600);
        var settings = window.GetVisualDescendants().OfType<FASettingsExpander>().Single(e => e.Header as string == "Core settings");
        settings.IsExpanded = true;
        Dispatcher.UIThread.RunJobs();

        var items = settings.GetVisualDescendants().OfType<FASettingsExpanderItem>().ToList();
        Assert.Contains(items[^1].GetVisualDescendants().OfType<Button>(), b => b.Content as string == "Reset all");
    }

    [AvaloniaFact]
    public async Task InfoBars_PutTheTitleAboveTheMessageAndActions()
    {
        var vm = await LoadCoresAsync();
        var detail = new CoreDetailViewModel(vm, "agg23.SNES");
        await detail.LoadAsync();

        var window = Show(new CoreDetailView { DataContext = detail }, height: 1200);

        var bar = window.GetVisualDescendants().OfType<StackedInfoBar>().Single(b => b.IsOpen);
        var heading = bar.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == "1 required file is missing");
        var message = bar.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text?.StartsWith("Some games", StringComparison.Ordinal) == true);
        var button = bar.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "Check again");
        Assert.True(heading.TranslatePoint(default, window)!.Value.Y < message.TranslatePoint(default, window)!.Value.Y);
        Assert.True(message.TranslatePoint(default, window)!.Value.Y < button.TranslatePoint(default, window)!.Value.Y);
        Assert.Equal("1 required file is missing", AutomationProperties.GetName(bar));

        // The template's one-line title and message are hidden, so nothing shows twice
        Assert.DoesNotContain(bar.GetVisualDescendants().OfType<TextBlock>(), t => t.Name is "Title" or "Message" && t.IsEffectivelyVisible);
    }

    [AvaloniaFact]
    public async Task List_WarnsWhileTheCardWritesSlowly()
    {
        var vm = await LoadCoresAsync();
        var window = Show(new CoresView { DataContext = vm });
        vm.Operation.Start("Installing agg23.SNES v0.5.0", "Downloading");

        vm.Operation.Report(new ReleaseInstallProgress(null, new InstallProgress(1, 4, 5_000_000, 20_000_000, 4_000_000)));
        Dispatcher.UIThread.RunJobs();
        Assert.DoesNotContain(vm.Operation.SlowMessage, VisibleTexts(window));

        vm.Operation.Report(new ReleaseInstallProgress(null, new InstallProgress(1, 4, 6_000_000, 20_000_000, 100_000)));
        Dispatcher.UIThread.RunJobs();
        Screenshot(window, "cores-slow-card");

        var texts = VisibleTexts(window);
        Assert.Contains("Copying files to the card · 1 of 4 · 6 MB of 20 MB · 100 KB/s · about 2 minutes left", texts);
        Assert.Contains(vm.Operation.SlowMessage, texts);
    }

    [AvaloniaFact]
    public async Task RemoteDetail_ShowsTheReadmeInsteadOfCardSections()
    {
        var vm = await LoadCoresAsync();
        var detail = new CoreDetailViewModel(vm, "jotego.jtcps2");
        await detail.LoadAsync();

        var window = Show(new CoreDetailView { DataContext = detail }, height: 1400);
        Screenshot(window, "core-detail-remote");

        var texts = VisibleTexts(window);
        Assert.Contains("Not installed", texts);
        Assert.Contains("README", texts);
        Assert.Contains("Verilog core of the Capcom CP System II.", texts);
        Assert.Contains("License key needed", texts);
        Assert.DoesNotContain("On the Pocket", texts);
        Assert.DoesNotContain("Required files", texts);
    }

    [AvaloniaFact]
    public async Task List_ShowsTheAiScoreInItsOwnColumn()
    {
        var vm = await LoadCoresAsync();

        var window = Show(new CoresView { DataContext = vm });

        Screenshot(window, "cores-ai");

        // agg23.SNES declares AI use
        TextBlock Tag(string id) => Rows(window).Single(r => (r.DataContext as CoreRowViewModel)?.Id == id)
            .GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text is "AI used" || t.Text?.StartsWith("Likely AI", StringComparison.Ordinal) == true);
        Assert.Equal("AI used", Tag("agg23.SNES").Text);
        var potential = Tag("me.Homebrew");
        Assert.Equal("Likely AI (44%)", potential.Text);

        // The longest tag fits its column
        var cell = potential.FindAncestorOfType<ContentControl>()!;
        Assert.True(potential.DesiredSize.Width <= cell.Bounds.Width + 0.5, $"{potential.DesiredSize.Width} > {cell.Bounds.Width}");
    }

    [AvaloniaFact]
    public async Task AiFilter_ShowsOnlyCoresOfThatKind()
    {
        var vm = await LoadCoresAsync();
        var window = Show(new CoresView { DataContext = vm });
        string[] Shown() => vm.Items.OfType<CoreRowViewModel>().Select(r => r.Id).ToArray();

        vm.SelectedAiFilter = vm.AiFilterOptions.Single(o => o.Name == "AI used");
        Assert.Equal(["agg23.SNES"], Shown());

        vm.SelectedAiFilter = vm.AiFilterOptions.Single(o => o.Name == "Likely AI");
        Assert.Equal(["me.Homebrew"], Shown());

        // Cores without a report are neither
        vm.SelectedTab = 1;
        Assert.Empty(Shown());
        Dispatcher.UIThread.RunJobs();
        Assert.Contains("No cores match the search and filters.", VisibleTexts(window));

        vm.SelectedAiFilter = vm.AiFilterOptions.Single(o => o.Name == "No AI used");
        Assert.Equal(["jotego.jtcps2"], Shown());

        vm.ClearSearchCommand.Execute(null);
        Assert.Equal("Any", vm.SelectedAiFilter.Name);
        Assert.Equal(2, Shown().Length);
    }

    [AvaloniaFact]
    public async Task SortMenu_ChecksAndPicksTheSort()
    {
        var vm = await LoadCoresAsync();
        var window = Show(new CoresView { DataContext = vm });
        Dispatcher.UIThread.RunJobs();

        var sort = window.GetVisualDescendants().OfType<Button>().Single(b => ToolTip.GetTip(b) is "Sort by: Name");
        sort.Flyout!.ShowAt(sort);
        Dispatcher.UIThread.RunJobs();
        Screenshot(window, "cores-sort-menu");
        var items = ((MenuFlyout)sort.Flyout).Items.OfType<MenuItem>().ToList();
        Assert.Equal(["Name", "Author", "Newest release"], items.Select(i => i.Header));
        Assert.True(items[0].IsChecked);

        items[1].RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Dispatcher.UIThread.RunJobs();

        Assert.Equal("Author", vm.SelectedSort.Name);
        Assert.True(items[1].IsChecked);
        Assert.False(items[0].IsChecked);
        Assert.Equal("Sort by: Author", ToolTip.GetTip(sort));
    }

    [AvaloniaFact]
    public async Task List_EmptyCardShowsWhatToDo()
    {
        Directory.Delete(_env.Paths.Cores, recursive: true);
        Directory.CreateDirectory(_env.Paths.Cores);

        var window = Show(new CoresView { DataContext = await LoadCoresAsync() });
        await SettleAsync();
        Screenshot(window, "cores-empty");

        var texts = VisibleTexts(window);
        Assert.Contains("No cores on this card yet", texts);
        Assert.Contains("Choose one under Available and install it.", texts);
    }

    [AvaloniaTheory]
    [InlineData(1300, false)]
    [InlineData(700, true)]
    public async Task Filters_MoveBelowTheSearchBoxWhenNarrow(int width, bool below)
    {
        var vm = await LoadCoresAsync();

        var window = Show(new CoresView { DataContext = vm });
        window.Width = width;
        Dispatcher.UIThread.RunJobs();
        Screenshot(window, $"cores-filters-{width}");

        var search = window.GetVisualDescendants().OfType<TextBox>().Single(t => AutomationProperties.GetName(t) == "Search cores");
        var filters = window.GetVisualDescendants().OfType<WrapPanel>().Single(p => p.Classes.Contains("filterBar"));
        var searchTop = search.TranslatePoint(default, window)!.Value.Y;
        var filtersTop = filters.TranslatePoint(default, window)!.Value.Y;
        Assert.Equal(below, filtersTop >= searchTop + search.Bounds.Height);

        var right = filters.TranslatePoint(new Point(filters.Bounds.Width, 0), window)!.Value.X;
        Assert.True(right <= width, $"Filters end at {right}, the window at {width}");
    }

    [AvaloniaFact]
    public async Task InstalledDetail_AboutStartsRightBelowTheHeader()
    {
        var vm = await LoadCoresAsync();
        var detail = new CoreDetailViewModel(vm, "agg23.SNES");
        await detail.LoadAsync();
        detail.IsMissingFilesOpen = false;

        var window = Show(new CoreDetailView { DataContext = detail }, height: 1400);
        Dispatcher.UIThread.RunJobs();

        var headline = window.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == "Update to v0.5.0 available");
        var about = window.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == "About");
        var gap = about.TranslatePoint(default, window)!.Value.Y - headline.TranslatePoint(default, window)!.Value.Y;
        Assert.InRange(gap, 0, 120);
    }

    [AvaloniaTheory]
    [InlineData(1000, false)]
    [InlineData(560, true)]
    public async Task InstalledDetail_ShowsTheBannerBesideTheFactsOrAboveWhenNarrow(int width, bool above)
    {
        _env.WriteBytes("Platforms/_images/snes.bin", CoresTestEnvironment.PlatformBanner());
        var vm = await LoadCoresAsync();
        var detail = new CoreDetailViewModel(vm, "agg23.SNES");
        await detail.LoadAsync();

        var window = Show(new CoreDetailView { DataContext = detail }, height: 2000);
        window.Width = width;
        Dispatcher.UIThread.RunJobs();
        Screenshot(window, $"core-detail-about-{width}");

        Assert.NotNull(detail.Banner);
        var banner = window.GetVisualDescendants().OfType<Border>().Single(b => b.Classes.Contains("banner"));
        var facts = window.GetVisualDescendants().OfType<StackPanel>().Single(p => p.Classes.Contains("info"));
        var bannerAt = banner.TranslatePoint(default, window)!.Value;
        var factsAt = facts.TranslatePoint(default, window)!.Value;
        Assert.True(banner.Bounds.Width > 100);
        Assert.Equal(above, factsAt.Y >= bannerAt.Y + banner.Bounds.Height);
        Assert.Equal(!above, factsAt.X >= bannerAt.X + banner.Bounds.Width);
    }

    [AvaloniaFact]
    public async Task InstalledDetail_ShowsTheAiCheckWithItsFindings()
    {
        var vm = await LoadCoresAsync();
        var detail = new CoreDetailViewModel(vm, "agg23.SNES");
        await detail.LoadAsync();

        var window = Show(new CoreDetailView { DataContext = detail }, height: 2600);
        var ai = window.GetVisualDescendants().OfType<FASettingsExpander>().Single(e => e.Name == "AiCheck");
        ai.IsExpanded = true;
        Dispatcher.UIThread.RunJobs();
        Screenshot(window, "core-detail-ai");

        var texts = VisibleTexts(window);
        Assert.Contains("AI check", texts);
        Assert.Contains("AI used", texts); // Verdict and the tag in the header
        Assert.Contains("100%", texts);
        Assert.Contains("Author declares AI use", texts);
        Assert.Contains("Of the last 26 commit messages 25 mention Claude", texts);
        Assert.Equal("AI check: AI used", AutomationProperties.GetName(ai));

        var link = window.GetVisualDescendants().OfType<HyperlinkButton>().Single(b => b.Content as string == "How the score works");
        link.Command!.Execute(null);
        Assert.Contains(AiCheckAbout, _env.OpenedUris);
    }

    private static Uri AiCheckAbout => Pockit.Core.Cores.AiCheckClient.AboutUrl;

    [AvaloniaFact]
    public async Task RemoteDetail_MoreMenuHidesTheCore()
    {
        var vm = await LoadCoresAsync();
        var detail = new CoreDetailViewModel(vm, "jotego.jtcps2");
        await detail.LoadAsync();

        var window = Show(new CoreDetailView { DataContext = detail });
        var more = window.GetVisualDescendants().OfType<Button>().Single(b => AutomationProperties.GetName(b) == "More options");
        more.Flyout!.ShowAt(more);
        Dispatcher.UIThread.RunJobs();
        Screenshot(window, "core-detail-more");
        var items = ((MenuFlyout)more.Flyout).Items.OfType<MenuItem>().ToList();

        Assert.Contains("Hide core", items.Where(i => i.IsVisible).Select(i => i.Header));
        Assert.All(items, i => Assert.IsType<SymbolIcon>(i.Icon));
        Assert.Equal("No signs of AI", detail.Ai.Verdict);
    }

    [AvaloniaFact]
    public async Task InstalledDetail_TogglingASettingKeepsTheOthers()
    {
        _env.Write("Cores/agg23.SNES/interact.json", """
            {"interact":{"variables":[
              {"name":"CPU Turbo","id":15,"type":"check","persist":true,"defaultval":0,"value":1},
              {"name":"Square Pixels","id":42,"type":"check","persist":true,"defaultval":0,"value":1},
              {"name":"Pseudo Transparency","id":41,"type":"check","persist":true,"defaultval":1,"value":1}]}}
            """);
        var vm = await LoadCoresAsync();
        var detail = new CoreDetailViewModel(vm, "agg23.SNES");
        await detail.LoadAsync();
        var window = Show(new CoreDetailView { DataContext = detail }, height: 2600);
        window.GetVisualDescendants().OfType<FASettingsExpander>().Single(e => e.Header as string == "Core settings").IsExpanded = true;
        Dispatcher.UIThread.RunJobs();
        ToggleSwitch Toggle(string name) => window.GetVisualDescendants().OfType<ToggleSwitch>().Single(t => AutomationProperties.GetName(t) == name);

        Toggle("CPU Turbo").IsChecked = true;
        Toggle("Square Pixels").IsChecked = true;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal([true, true, true], new[] { "CPU Turbo", "Square Pixels", "Pseudo Transparency" }.Select(n => Toggle(n).IsChecked));
        Assert.Equal([1L, 1L, 1L], detail.CoreSettings!.Settings.Select(s => s.IsOn ? 1L : 0L));
    }

    [AvaloniaFact]
    public void InstallDialog_ShowsTheFileTree()
    {
        var window = Show(new InstallPackageView { DataContext = new InstallPackageViewModel() }, height: 500);
        foreach (var item in window.GetVisualDescendants().OfType<TreeViewItem>())
        {
            item.IsExpanded = true;
        }

        Dispatcher.UIThread.RunJobs();
        Screenshot(window, "install-dialog");

        var texts = VisibleTexts(window);
        Assert.Contains("Already on the card", texts);
        Assert.Contains("2 of 4 files selected", texts);
    }

    [Fact]
    public void InstallDialog_FolderBoxesFollowTheirFiles()
    {
        var vm = new InstallPackageViewModel();
        var cores = vm.Roots.Single(r => r.Name == "Cores");
        var platforms = vm.Roots.Single(r => r.Name == "Platforms");

        Assert.True(cores.IsChecked);
        Assert.False(platforms.IsChecked); // The existing platform is kept
        Assert.Equal("2 of 4 files selected", vm.Summary);

        cores.Children.Single().Children.First().IsChecked = false;
        Assert.Null(cores.IsChecked);

        cores.IsChecked = true;
        Assert.All(cores.Files, f => Assert.True(f.IsChecked));
        Assert.Equal("2 of 4 files selected", vm.Summary);

        cores.IsChecked = false;
        Assert.False(vm.HasSelection);
    }
}

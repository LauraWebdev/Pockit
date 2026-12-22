using System.Text.Json.Nodes;
using Pockit.App.ViewModels;
using Pockit.Core.Cores;
using Pockit.Core.Storage;

namespace Pockit.App.Tests;

public sealed class CoresViewModelTests : IDisposable
{
    private readonly CoresTestEnvironment _env = new();

    public void Dispose() => _env.Dispose();

    private static IReadOnlyList<CoreRowViewModel> Rows(CoresViewModel vm) => vm.Items.OfType<CoreRowViewModel>().ToArray();

    private static IReadOnlyList<string> Groups(CoresViewModel vm) => vm.Items.OfType<CoreGroupViewModel>().Select(g => $"{g.Title} · {g.Count}").ToArray();

    [Fact]
    public async Task Load_ShowsInstalledCoresWithUpdatesFirst()
    {
        var vm = _env.CreateCores();

        await vm.LoadAsync(refresh: false);

        Assert.Equal(["Updates available · 1", "Up to date · 1"], Groups(vm));
        Assert.Equal(["agg23.SNES", "me.Homebrew"], Rows(vm).Select(r => r.Id));
        var snes = Rows(vm)[0];
        Assert.Equal("Super Nintendo", snes.Title); // The card's platform name wins
        Assert.Equal("agg23 · Console · v0.4.4", snes.Subtitle);
        Assert.Contains(snes.Tags, t => t.Text == "Update 0.5.0" && t.IsCaution);
        Assert.Equal(1, vm.UpdateCount);
        Assert.Equal("Installed (2)", vm.InstalledTabText);
        Assert.Equal("Available (2)", vm.AvailableTabText);
    }

    [Theory]
    [InlineData("""{"a.Core":{"overall_score":0.5},"A.core":{"overall_score":0.9}}""")] // The same core twice in different case
    [InlineData("""not json""")]
    public async Task Load_ShowsTheListsWhenTheAiReportCantBeRead(string report)
    {
        _env.AiReport = report;
        var vm = _env.CreateCores();

        await vm.LoadAsync(refresh: false);
        await vm.CheckAgainCommand.ExecuteAsync(null);

        Assert.Equal(2, vm.InstalledCount);
        Assert.Equal(2, vm.AvailableCount);
        Assert.False(vm.IsErrorOpen);
    }

    [Fact]
    public async Task AvailableTab_ShowsLibraryCoresWithHints()
    {
        var vm = _env.CreateCores();
        await vm.LoadAsync(refresh: false);

        vm.SelectedTab = 1;

        Assert.Equal(["From the openFPGA core library · 2"], Groups(vm));
        var rows = Rows(vm).ToDictionary(r => r.Id);
        Assert.Contains(rows["jotego.jtcps2"].Tags, t => t.Text == "License required");
        Assert.Contains(rows["spiritualized.GG"].Tags, t => t.Text == "Needs firmware 9.0" && t.IsCritical);
        Assert.False(vm.IsUpdateBarVisible);
    }

    [Fact]
    public async Task SearchAndCategory_FilterTheRows()
    {
        var vm = _env.CreateCores();
        await vm.LoadAsync(refresh: false);
        vm.SelectedTab = 1;

        vm.SearchText = "capcom";
        Assert.Equal(["jotego.jtcps2"], Rows(vm).Select(r => r.Id));

        vm.SearchText = "arcade";
        Assert.Equal(["jotego.jtcps2"], Rows(vm).Select(r => r.Id));

        vm.SearchText = null;
        vm.SelectedCategory = "Handheld";
        Assert.Equal(["spiritualized.GG"], Rows(vm).Select(r => r.Id));

        vm.SelectedCategory = "Console";
        Assert.Empty(Rows(vm));
        Assert.True(vm.IsSearchEmpty);
    }

    [Fact]
    public async Task Group_IsKeptPerTab()
    {
        var vm = _env.CreateCores();
        await vm.LoadAsync(refresh: false);
        Assert.Equal(["Status", "Category", "Author", "None"], vm.GroupOptions.Select(o => o.Name));

        vm.SelectedGroup = vm.GroupOptions.Single(o => o.Name == "Author");
        Assert.Equal(["agg23 · 1", "me · 1"], Groups(vm));
        Assert.Equal("Group by: Author", vm.GroupingTooltip);

        vm.SelectedTab = 1;
        Assert.Equal(["Category", "Author", "None"], vm.GroupOptions.Select(o => o.Name));
        Assert.Equal("None", vm.SelectedGroup.Name);
        vm.SelectedGroup = vm.GroupOptions.Single(o => o.Name == "Category");
        Assert.Equal(["Arcade · 1", "Handheld · 1"], Groups(vm));

        vm.SelectedTab = 0;
        Assert.Equal("Author", vm.SelectedGroup.Name);
        vm.SelectedGroup = vm.GroupOptions.Single(o => o.IsNone);
        Assert.Equal(["Installed · 2"], Groups(vm));
    }

    [Fact]
    public async Task HiddenCores_LeaveAvailable()
    {
        var vm = _env.CreateCores();
        await vm.LoadAsync(refresh: false);
        vm.SelectedTab = 1;

        vm.Hide("jotego.jtcps2");

        Assert.Equal(["spiritualized.GG"], Rows(vm).Select(r => r.Id));
        Assert.Equal(["jotego.jtcps2"], _env.Settings.HiddenCoreList);
    }

    [Fact]
    public async Task Offline_StillShowsTheCard()
    {
        _env.Offline = true;
        var vm = _env.CreateCores();

        await vm.LoadAsync(refresh: false);

        Assert.True(vm.IsErrorOpen);
        Assert.Equal("Can't reach the core library", vm.ErrorTitle);
        Assert.Equal(["agg23.SNES", "me.Homebrew"], Rows(vm).Select(r => r.Id));
    }

    [Fact]
    public async Task Load_WithoutCores_ShowsTheEmptyMessage()
    {
        Directory.Delete(_env.Paths.Cores, recursive: true);
        Directory.CreateDirectory(_env.Paths.Cores);
        var vm = _env.CreateCores();

        await vm.LoadAsync(refresh: false);

        Assert.True(vm.IsEmpty);
        Assert.Equal("No cores on the card yet. Install one from Available.", vm.EmptyText);
        vm.SelectedTab = 1;
        Assert.False(vm.IsEmpty);
    }

    [Fact]
    public async Task CheckAgain_ShowsAnOlderListUntilTheLibraryAnswersAgain()
    {
        var vm = _env.CreateCores();
        await vm.LoadAsync(refresh: false);
        Assert.False(vm.Stale.IsOpen);

        _env.Offline = true;
        await vm.CheckAgainCommand.ExecuteAsync(null);
        Assert.True(vm.Stale.IsOpen);
        Assert.False(vm.IsErrorOpen);

        _env.Offline = false;
        await vm.Stale.CheckAgainCommand.ExecuteAsync(null);
        Assert.False(vm.Stale.IsOpen);
    }

    [Fact]
    public async Task UpdateAll_InstallsTheLatestReleases()
    {
        var vm = _env.CreateCores();
        await vm.LoadAsync(refresh: false);

        await vm.UpdateAllCommand.ExecuteAsync(null);

        Assert.Equal(["Update 1 core?"], _env.Dialogs.Asked);
        Assert.Contains("\"0.5.0\"", _env.Read("Cores/agg23.SNES/core.json"));
        Assert.Equal(0, vm.UpdateCount);
        Assert.False(vm.Operation.IsActive);
        Assert.True(vm.Notice.IsOpen);
        Assert.Equal("Updated 1 core", vm.Notice.Title);
    }

    [Fact]
    public async Task UpdateAll_DoesNothingWhenCancelled()
    {
        var vm = _env.CreateCores();
        await vm.LoadAsync(refresh: false);
        _env.Dialogs.Answer = false;

        await vm.UpdateAllCommand.ExecuteAsync(null);

        Assert.Contains("\"0.4.4\"", _env.Read("Cores/agg23.SNES/core.json"));
    }

    [Fact]
    public async Task InstallRelease_AsksWhichFilesToInstall()
    {
        var vm = _env.CreateCores();
        await vm.LoadAsync(refresh: false);
        var gg = vm.Catalog.Single(c => c.Id == "spiritualized.GG");
        InstallPackageViewModel? shown = null;
        _env.Dialogs.OnPackage = package => shown = package;

        Assert.True(await vm.InstallReleaseAsync(gg, gg.Latest));

        Assert.Equal(["Install spiritualized.GG v1.2.0"], _env.Dialogs.Asked);
        Assert.Equal("1 of 1 files selected", shown!.Summary);
        Assert.True(File.Exists(_env.Paths.Resolve("Cores/spiritualized.GG/core.json")));
        Assert.False(vm.IsBusy);
        Assert.Equal("Installed spiritualized.GG v1.2.0", vm.Notice.Title);
    }

    [Fact]
    public async Task InstallRelease_InstallsNothingWhenCancelled()
    {
        var vm = _env.CreateCores();
        await vm.LoadAsync(refresh: false);
        var gg = vm.Catalog.Single(c => c.Id == "spiritualized.GG");
        _env.Dialogs.Answer = false;

        Assert.False(await vm.InstallReleaseAsync(gg, gg.Latest));

        Assert.False(Directory.Exists(_env.Paths.Resolve("Cores/spiritualized.GG")));
        Assert.False(vm.IsErrorOpen);
        Assert.False(vm.IsBusy);
        Assert.False(vm.Notice.IsOpen);
    }

    [Fact]
    public void Operation_ShowsWhatIsOnTheCardAndTheTimeLeft()
    {
        var operation = new CoreOperationViewModel();
        operation.Start("Installing agg23.SNES v0.5.0", "Downloading");

        operation.Report(new ReleaseInstallProgress(null, new InstallProgress(1, 4, 5_000_000, 20_000_000)));

        Assert.Equal(25, operation.Progress);
        Assert.Equal("Copying files to the card · 1 of 4 · 5 MB of 20 MB", operation.Status);
        Assert.False(operation.IsSlow);

        operation.Report(new ReleaseInstallProgress(null, new InstallProgress(2, 4, 10_000_000, 20_000_000, 5_000_000)));

        Assert.Equal("Copying files to the card · 2 of 4 · 10 MB of 20 MB · 5 MB/s", operation.Status);
        Assert.False(operation.IsSlow);
    }

    [Fact]
    public void Operation_WarnsWhenTheCardWritesSlowly()
    {
        var operation = new CoreOperationViewModel();
        operation.Start("Installing agg23.SNES v0.5.0", "Downloading");

        operation.Report(new ReleaseInstallProgress(null, new InstallProgress(1, 4, 5_000_000, 20_000_000, 100_000)));

        Assert.Equal("Copying files to the card · 1 of 4 · 5 MB of 20 MB · 100 KB/s · about 3 minutes left", operation.Status);
        Assert.True(operation.IsSlow);

        // The hint stays for the rest of the copy, and goes with the next one
        operation.Report(new ReleaseInstallProgress(null, new InstallProgress(1, 4, 6_000_000, 20_000_000, 400_000)));
        Assert.Equal("Copying files to the card · 1 of 4 · 6 MB of 20 MB · 400 KB/s · about 40 seconds left", operation.Status);
        Assert.True(operation.IsSlow);

        operation.Start("Installing spiritualized.GG v1.2.0", "Downloading");
        Assert.False(operation.IsSlow);
    }

    [Fact]
    public async Task InstallFromZip_InstallsTheSelectedFiles()
    {
        var zip = Path.Combine(_env.Paths.Root, "..", "new.zip");
        await File.WriteAllBytesAsync(zip, Pockit.Core.Tests.TestZip.Create(
            ("Cores/me.New/core.json", CoresTestEnvironment.CoreJson("me", "New", "snes", "1.0")),
            ("Cores/me.New/extra.bin", "extra"),
            ("Platforms/snes.json", "replaced")));
        _env.Dialogs.ZipToPick = zip;
        _env.Dialogs.OnPackage = package =>
        {
            var extra = package.Roots.SelectMany(r => r.Files).Single(f => f.Name == "extra.bin");
            extra.IsChecked = false;
        };
        var vm = _env.CreateCores();
        await vm.LoadAsync(refresh: false);

        await vm.InstallFromZipCommand.ExecuteAsync(null);

        Assert.True(File.Exists(_env.Paths.Resolve("Cores/me.New/core.json")));
        Assert.False(File.Exists(_env.Paths.Resolve("Cores/me.New/extra.bin")));
        Assert.DoesNotContain("replaced", _env.Read("Platforms/snes.json")); // Existing platforms are kept by default
        Assert.Contains(Rows(vm), r => r.Id == "me.New");
        Assert.Equal("Installed", vm.Notice.Title);
    }

    [Fact]
    public async Task InstallFromZip_ExplainsFilesThatArentZips()
    {
        var file = Path.Combine(_env.Paths.Root, "..", "not.zip");
        await File.WriteAllTextAsync(file, "not a zip");
        _env.Dialogs.ZipToPick = file;
        var vm = _env.CreateCores();

        await vm.InstallFromZipCommand.ExecuteAsync(null);

        Assert.Equal("Can't open the file", vm.ErrorTitle);
        Assert.Empty(_env.Dialogs.Asked);
    }

    [Fact]
    public async Task OpenCore_OpensTheDetailPage()
    {
        var vm = _env.CreateCores();
        var host = new RecordingHost();
        vm.Host = host;
        await vm.LoadAsync(refresh: false);

        vm.OpenCoreCommand.Execute(Rows(vm)[0]);

        Assert.Equal("Super Nintendo", host.Titles.Single());
        Assert.IsType<CoreDetailViewModel>(host.Pages.Single());
    }

    private sealed class RecordingHost : IPageHost
    {
        public List<string> Titles { get; } = [];

        public List<ViewModelBase> Pages { get; } = [];

        public void OpenSubPage(string title, ViewModelBase page)
        {
            Titles.Add(title);
            Pages.Add(page);
        }

        public void CloseSubPage(ViewModelBase page) => Pages.Remove(page);

        public void RenameSubPage(ViewModelBase page, string title) => Titles[Pages.IndexOf(page)] = title;

        public void Navigate(string section)
        {
        }
    }
}

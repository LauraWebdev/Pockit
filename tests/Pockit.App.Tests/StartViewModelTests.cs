using Pockit.App.Services;
using Pockit.App.ViewModels;
using Pockit.Core.Recents;
using Pockit.Core.Storage;
using Pockit.Core.Tests;

namespace Pockit.App.Tests;

public sealed class StartViewModelTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

    private readonly TempDirectory _temp = new();
    private readonly RecentFolderStore _store;

    public StartViewModelTests()
    {
        _store = new RecentFolderStore(Path.Combine(_temp.Path, "recent-folders.json"));
    }

    public void Dispose() => _temp.Dispose();

    private string MakePocketFolder(string name)
    {
        var root = Path.Combine(_temp.Path, name);
        Directory.CreateDirectory(Path.Combine(root, "Assets"));
        Directory.CreateDirectory(Path.Combine(root, "Cores"));
        File.WriteAllText(Path.Combine(root, DeviceInfo.FileName), """{ "firmware": { "runtime": { "byte": 37 } } }""");
        return root;
    }

    private string MakeFolder(string name) => Directory.CreateDirectory(Path.Combine(_temp.Path, name)).FullName;

    private async Task<StartViewModel> CreateAsync(params string[] recents)
    {
        // first = newest
        var list = new RecentFolderList(recents.Select((path, i) => new RecentFolder(path, Now.AddMinutes(-i - 1))));
        await _store.SaveAsync(list);

        var vm = new StartViewModel(_store, new FixedTime(Now));
        await vm.LoadAsync();
        return vm;
    }

    [Fact]
    public async Task OpeningAPocketFolder_RaisesFolderOpenedAndRemembersIt()
    {
        var pocket = MakePocketFolder("Pocket");
        var vm = await CreateAsync();
        PocketFolderCheck? opened = null;
        vm.FolderOpened += (_, check) => opened = check;

        await vm.OpenAsync(pocket);

        Assert.NotNull(opened);
        Assert.Equal(new FirmwareVersion(2, 5), opened.Device!.FirmwareVersion);
        Assert.False(vm.HasError);
        Assert.Equal(pocket, Assert.Single((await _store.LoadAsync()).Items).Path);
    }

    [Fact]
    public async Task OpeningAFolderThatIsNoPocket_ShowsAnErrorAndDoesNotAddIt()
    {
        var folder = MakeFolder("Photos");
        var vm = await CreateAsync();
        var raised = false;
        vm.FolderOpened += (_, _) => raised = true;

        await vm.OpenAsync(folder);

        Assert.False(raised);
        Assert.True(vm.HasError);
        Assert.Equal("Not an Analogue Pocket folder", vm.ErrorTitle);
        Assert.Contains("Analogue_Pocket.json", vm.ErrorMessage);
        Assert.Empty((await _store.LoadAsync()).Items);
        Assert.True(vm.ShowEmpty);
    }

    [Fact]
    public async Task OpeningARecentThatIsGone_ShowsAnErrorAndKeepsTheEntry()
    {
        var gone = Path.Combine(_temp.Path, "unplugged");
        var vm = await CreateAsync(gone);

        await vm.OpenRecentCommand.ExecuteAsync(vm.Items[0]);

        Assert.Equal("Folder not found", vm.ErrorTitle);
        Assert.Single(vm.Items);
        Assert.False(vm.Items[0].IsAvailable);
        Assert.Equal("Not connected", vm.Items[0].StatusText);
    }

    [Fact]
    public async Task OpeningARecentThatIsMissingCores_NamesTheFolder()
    {
        var pocket = MakePocketFolder("Pocket");
        Directory.Delete(Path.Combine(pocket, "Cores"));
        var vm = await CreateAsync(pocket);

        await vm.OpenRecentCommand.ExecuteAsync(vm.Items[0]);

        Assert.Contains("has no Cores folder", vm.ErrorMessage);
    }

    [Fact]
    public async Task OpeningARecent_MovesItToTheTop()
    {
        var first = MakePocketFolder("First");
        var second = MakePocketFolder("Second");
        var vm = await CreateAsync(first, second);
        Assert.Equal(first, vm.Items[0].Path);

        await vm.OpenRecentCommand.ExecuteAsync(vm.Items[1]);

        Assert.Equal([second, first], vm.Items.Select(i => i.Path));
    }

    [Fact]
    public async Task ASuccessfulOpen_ClearsAnEarlierError()
    {
        var vm = await CreateAsync();
        await vm.OpenAsync(MakeFolder("Photos"));

        await vm.OpenAsync(MakePocketFolder("Pocket"));

        Assert.False(vm.HasError);
    }

    [Fact]
    public async Task Remove_TakesTheEntryOffAndSaves_WithoutTouchingTheFolder()
    {
        var pocket = MakePocketFolder("Pocket");
        var vm = await CreateAsync(pocket);

        await vm.RemoveCommand.ExecuteAsync(vm.Items[0]);

        Assert.Empty(vm.Items);
        Assert.Empty((await _store.LoadAsync()).Items);
        Assert.True(Directory.Exists(pocket));
    }

    [Fact]
    public async Task Search_FiltersByNameAndPath()
    {
        var vm = await CreateAsync(MakePocketFolder("Main card"), MakePocketFolder("Backup"));

        vm.Query = "backup";
        Assert.Equal(["Backup"], vm.Items.Select(i => i.Name));

        vm.Query = Path.GetFileName(_temp.Path);
        Assert.Equal(2, vm.Items.Count);

        vm.Query = "nothing like this";
        Assert.Empty(vm.Items);
        Assert.True(vm.ShowNoResults);
        Assert.False(vm.ShowEmpty);

        vm.ClearQueryCommand.Execute(null);
        Assert.Equal(2, vm.Items.Count);
    }

    [Fact]
    public async Task Browse_OpensThePickedFolder_AndIgnoresCancel()
    {
        var pocket = MakePocketFolder("Pocket");
        var picker = new FakePicker();
        var vm = await CreateAsync();
        vm.FolderPicker = picker;
        var opened = 0;
        vm.FolderOpened += (_, _) => opened++;

        picker.Result = null;
        await vm.BrowseCommand.ExecuteAsync(null);
        Assert.Equal(0, opened);

        picker.Result = pocket;
        await vm.BrowseCommand.ExecuteAsync(null);
        Assert.Equal(1, opened);
    }

    [Theory]
    [InlineData(0, "Today, ")]
    [InlineData(1, "Yesterday")]
    public void FormatWhen_UsesRelativeWordsForRecentDays(int daysAgo, string expectedStart)
    {
        var now = new DateTimeOffset(2026, 12, 10, 15, 0, 0, TimeSpan.Zero);

        var text = RecentFolderItemViewModel.FormatWhen(now.AddDays(-daysAgo).AddHours(-1), now);

        Assert.StartsWith(expectedStart, text);
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class FakePicker : IFolderPicker
    {
        public string? Result { get; set; }

        public Task<string?> PickFolderAsync(string title) => Task.FromResult(Result);
    }
}

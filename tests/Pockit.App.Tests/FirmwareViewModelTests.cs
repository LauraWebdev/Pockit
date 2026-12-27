using System.Net;
using System.Security.Cryptography;
using Pockit.App.ViewModels;
using Pockit.Core.Api;
using Pockit.Core.Firmware;
using Pockit.Core.Net;
using Pockit.Core.Storage;
using Pockit.Core.Tests;

namespace Pockit.App.Tests;

public sealed class FirmwareViewModelTests : IDisposable
{
    private static readonly byte[] FirmwareBytes = Enumerable.Range(0, 50_000).Select(i => (byte)(i % 13)).ToArray();

    private const string ListJson = """
        [
          {"version":"3.0","publishedAt":"2026-12-07T07:57:33-08:00","url":"https://www.analogue.co/support/pocket/firmware/3.0"},
          {"version":"2.7","publishedAt":"2026-09-04T09:17:08-07:00","url":"https://www.analogue.co/support/pocket/firmware/2.7"},
          {"version":"2.6.0","publishedAt":"2026-06-17T08:00:01-07:00","url":"https://www.analogue.co/support/pocket/firmware/2.6.0"},
          {"version":"1.1-beta-7","publishedAt":"2022-08-01T08:00:00-07:00","url":"https://www.analogue.co/support/pocket/firmware/1.1-beta-7"}
        ]
        """;

    private readonly TempDirectory _temp = new();
    private readonly List<Uri> _opened = [];
    private readonly List<string> _asked = [];
    private bool _agree = true;
    private bool _offline;
    private string? _md5;

    public FirmwareViewModelTests()
    {
        Root = Path.Combine(_temp.Path, "card");
        Directory.CreateDirectory(Root);
        Handler = new StubHttpHandler(Respond);
    }

    private string Root { get; }

    private StubHttpHandler Handler { get; }

    public void Dispose() => _temp.Dispose();

    private HttpResponseMessage Respond(HttpRequestMessage request)
    {
        if (_offline)
        {
            throw new HttpRequestException("offline");
        }

        var path = request.RequestUri!.AbsolutePath;
        if (path.EndsWith("/list"))
        {
            return StubHttpHandler.Json(ListJson);
        }

        if (path.EndsWith("/details"))
        {
            var version = path.Split('/')[^2];
            var md5 = _md5 ?? Convert.ToHexStringLower(MD5.HashData(FirmwareBytes));
            return StubHttpHandler.Json($$"""
                {"version":"{{version}}","download_url":"https://assets.analogue.co/firmware/{{version}}.bin","md5":"{{md5}}",
                 "file_name":"pocket_firmware_{{version.Replace('.', '_')}}.bin","file_size":"0.05MB",
                 "release_notes_markdown":"## General\n\n- New: Something for {{version}}\n"}
                """);
        }

        if (path.EndsWith(".bin"))
        {
            return StubHttpHandler.Bytes(FirmwareBytes);
        }

        return StubHttpHandler.Status(HttpStatusCode.NotFound);
    }

    private FirmwareViewModel Create(FirmwareVersion? installed = null)
    {
        var http = Handler.CreateClient();
        var client = new AnalogueFirmwareClient(new CachedApiClient(http, new ApiCache(Path.Combine(_temp.Path, "cache")), TimeProvider.System));
        var device = new DeviceInfo("Analogue Pocket", null, installed ?? new FirmwareVersion(2, 5), new DateOnly(2025, 3, 18));
        return new FirmwareViewModel(Root, device, client, new FirmwareDownloader(new FileDownloader(http)), uri =>
        {
            _opened.Add(uri);
            return Task.CompletedTask;
        }, (title, _, _) =>
        {
            _asked.Add(title);
            return Task.FromResult(_agree);
        });
    }

    [Fact]
    public async Task Load_ShowsTheNewestStableReleaseAsAnUpdate()
    {
        var vm = Create();

        await vm.LoadAsync(refresh: false);

        Assert.Equal("3.0", vm.Latest?.Name);
        Assert.Equal("Firmware 3.0 is available", vm.Headline);
        Assert.True(vm.ShowDownloadLatest);
        Assert.False(vm.ShowCheckAgain);
        Assert.True(vm.IsUpdateIcon);
        Assert.Equal("What's new in 3.0", vm.LatestTitle);
        Assert.Contains(vm.LatestNotes, n => n.Text == "New: Something for 3.0");
    }

    [Fact]
    public async Task Load_LeavesBetasOutOfTheHistory()
    {
        var vm = Create();

        await vm.LoadAsync(refresh: false);

        Assert.Equal(["3.0", "2.7", "2.6.0"], vm.Releases.Select(r => r.Name));
    }

    [Fact]
    public async Task Load_MarksTheInstalledRelease_EvenWithAPatchNumber()
    {
        var vm = Create(new FirmwareVersion(2, 6));

        await vm.LoadAsync(refresh: false);

        var installed = Assert.Single(vm.Releases, r => r.IsInstalled);
        Assert.Equal("2.6.0", installed.Name);
        Assert.False(installed.CanDownload);
    }

    [Fact]
    public async Task Load_WithTheLatestInstalled_SaysUpToDate()
    {
        var vm = Create(new FirmwareVersion(3, 0));

        await vm.LoadAsync(refresh: false);

        Assert.Equal("Your Pocket is up to date", vm.Headline);
        Assert.False(vm.ShowDownloadLatest);
        Assert.True(vm.ShowCheckAgain);
        Assert.True(vm.IsCheckIcon);
    }

    [Fact]
    public async Task Load_Offline_ShowsAnErrorWithTryAgain()
    {
        _offline = true;
        var vm = Create();

        await vm.LoadAsync(refresh: false);

        Assert.Equal("Couldn't check for updates", vm.Headline);
        Assert.True(vm.IsErrorOpen);
        Assert.Equal("Can't reach Analogue", vm.ErrorTitle);
        Assert.Equal("Try again", vm.RetryText);

        _offline = false;
        await vm.RetryCommand.ExecuteAsync(null);

        Assert.False(vm.IsErrorOpen);
        Assert.Equal("Firmware 3.0 is available", vm.Headline);
    }

    [Fact]
    public async Task CheckAgain_Offline_ShowsTheCachedListAsOlder()
    {
        var vm = Create();
        await vm.LoadAsync(refresh: false);
        _offline = true;

        await vm.CheckAgainCommand.ExecuteAsync(null);

        Assert.True(vm.Stale.IsOpen);
        Assert.False(vm.IsErrorOpen);
        Assert.Equal("3.0", vm.Latest?.Name);
    }

    [Fact]
    public async Task EnsureLoaded_AsksAnalogueOnlyOnce()
    {
        var vm = Create();

        await vm.EnsureLoadedAsync();
        await vm.EnsureLoadedAsync();

        Assert.Equal(1, Handler.RequestsTo("https://www.analogue.co/support/pocket/firmware/list"));
    }

    [Fact]
    public async Task DownloadLatest_PutsTheCheckedFileOnTheCard()
    {
        var vm = Create();
        await vm.LoadAsync(refresh: false);

        await vm.DownloadLatestCommand.ExecuteAsync(null);

        var path = Path.Combine(Root, "pocket_firmware_3_0.bin");
        Assert.Equal(FirmwareBytes, await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken));
        Assert.False(vm.IsDownloading);
        Assert.Equal("Firmware 3.0 is ready to install", vm.Headline);
        Assert.True(vm.IsReadyOpen);
        Assert.False(vm.ShowDownloadLatest);
        Assert.Equal("pocket_firmware_3_0.bin", Assert.Single(vm.Files).FileName);
    }

    [Fact]
    public async Task Download_WithAWrongChecksum_ShowsDownloadAgain()
    {
        _md5 = new string('0', 32);
        var vm = Create();
        await vm.LoadAsync(refresh: false);

        await vm.DownloadLatestCommand.ExecuteAsync(null);

        Assert.True(vm.IsErrorOpen);
        Assert.Equal("The file is damaged", vm.ErrorTitle);
        Assert.Equal("Download again", vm.RetryText);
        Assert.Empty(vm.Files);
        Assert.Empty(Directory.GetFileSystemEntries(Root));
        Assert.Equal("Firmware 3.0 is available", vm.Headline);
    }

    [Fact]
    public async Task ExistingNewerFile_IsReadyToInstall_UntilDeleted()
    {
        var path = Path.Combine(Root, "pocket_firmware_2_7.bin");
        await File.WriteAllTextAsync(path, "x", TestContext.Current.CancellationToken);
        var vm = Create();

        Assert.Equal("Firmware 2.7 is ready to install", vm.Headline);
        Assert.True(vm.IsReadyOpen);

        await vm.DeleteFileCommand.ExecuteAsync(vm.Files.Single());

        Assert.Equal(["Delete pocket_firmware_2_7.bin?"], _asked);
        Assert.Equal("Deleted pocket_firmware_2_7.bin", vm.Notice.Title);
        Assert.False(File.Exists(path));
        Assert.Empty(vm.Files);
        Assert.False(vm.IsReadyOpen);
    }

    [Fact]
    public async Task DeleteFile_KeepsTheFile_WhenCancelled()
    {
        var path = Path.Combine(Root, "pocket_firmware_2_7.bin");
        await File.WriteAllTextAsync(path, "x", TestContext.Current.CancellationToken);
        var vm = Create();
        _agree = false;

        await vm.DeleteFileCommand.ExecuteAsync(vm.Files.Single());

        Assert.True(File.Exists(path));
        Assert.Single(vm.Files);
    }

    [Fact]
    public async Task ClosingTheReadyBar_KeepsItClosed()
    {
        await File.WriteAllTextAsync(Path.Combine(Root, "pocket_firmware_2_7.bin"), "x", TestContext.Current.CancellationToken);
        var vm = Create();

        vm.IsReadyOpen = false;
        await vm.LoadAsync(refresh: false);

        Assert.False(vm.IsReadyOpen);
    }

    [Fact]
    public async Task ReleaseNotes_LoadWhenOpened()
    {
        var vm = Create();
        await vm.LoadAsync(refresh: false);
        var older = vm.Releases.Single(r => r.Name == "2.7");

        await older.ToggleNotesCommand.ExecuteAsync(null);

        Assert.True(older.IsNotesOpen);
        Assert.Equal("Hide notes", older.NotesButtonText);
        Assert.Contains(older.Notes, n => n.Text == "New: Something for 2.7");
        Assert.Null(older.NotesStatus);
    }

    [Fact]
    public async Task Download_HoldsBackTheRestartForAnUpdate()
    {
        var vm = Create();
        var main = new MainViewModel(new PocketFolderCheck(Root, PocketFolderProblem.None, new DeviceInfo(null, null, new FirmwareVersion(2, 5), null)),
            new SettingsViewModel(), vm, new CoresViewModel(), new PlatformsViewModel(), new PalettesViewModel(), new ScreenshotsViewModel(), new CameraViewModel(), new SavesViewModel());
        var updates = main.Settings.Updates;
        List<bool> busy = [];
        updates.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(UpdateViewModel.IsCardBusy))
            {
                busy.Add(updates.IsCardBusy);
            }
        };
        await vm.EnsureLoadedAsync();

        await vm.DownloadLatestCommand.ExecuteAsync(null);

        Assert.Equal([true, false], busy);
    }
}

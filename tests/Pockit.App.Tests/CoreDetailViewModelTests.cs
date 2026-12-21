using System.Text.Json.Nodes;
using Pockit.App.ViewModels;

namespace Pockit.App.Tests;

public sealed class CoreDetailViewModelTests : IDisposable
{
    private readonly CoresTestEnvironment _env = new();

    public void Dispose() => _env.Dispose();

    private async Task<(CoresViewModel Cores, CoreDetailViewModel Detail)> OpenAsync(string coreId)
    {
        var cores = _env.CreateCores();
        await cores.LoadAsync(refresh: false);
        var detail = new CoreDetailViewModel(cores, coreId);
        await detail.LoadAsync();
        return (cores, detail);
    }

    [Fact]
    public async Task Installed_ShowsHeaderAboutAndUpdate()
    {
        var (_, detail) = await OpenAsync("agg23.SNES");

        Assert.True(detail.IsInstalled);
        Assert.Equal("Super Nintendo", detail.Title);
        Assert.Equal("agg23.SNES · v0.4.4 installed · by agg23", detail.Subtitle);
        Assert.Equal("Update to v0.5.0", detail.PrimaryActionText);
        Assert.Equal("The SNES core", detail.Description);
        Assert.Contains(detail.Facts, f => f.Label == "Platform" && f.Value == "Nintendo · 1990 · Console");
        Assert.Equal([true, true, false, false], detail.Features.Select(f => f.IsSupported));
    }

    [Fact]
    public async Task Installed_ShowsMissingRequiredFiles()
    {
        var (_, detail) = await OpenAsync("agg23.SNES");

        Assert.True(detail.IsMissingFilesOpen);
        Assert.Equal("1 required file is missing", detail.MissingFilesTitle);
        Assert.Equal("0 of 1 ready", detail.FilesSummary);

        _env.Write("Assets/snes/common/bios.bin");
        await detail.CheckFilesAgainCommand.ExecuteAsync(null);

        Assert.False(detail.IsMissingFilesOpen);
        Assert.Equal("1 of 1 ready", detail.FilesSummary);
    }

    [Fact]
    public async Task Settings_AreSavedWhenChanged()
    {
        var (_, detail) = await OpenAsync("agg23.SNES");
        var turbo = detail.CoreSettings!.Settings.Single(s => s.Name == "CPU Turbo");

        turbo.IsOn = true;
        await WaitForFileAsync("Settings/agg23.SNES/Interact/_core/interact_persist.json");

        var saved = JsonNode.Parse(_env.Read("Settings/agg23.SNES/Interact/_core/interact_persist.json"))!;
        Assert.Equal(1, (int)saved["interact_persist"]!["variables"]![0]!["val"]!);
        Assert.Equal(["CPU Turbo", "Controller"], detail.CoreSettings.Settings.Select(s => s.Name));
        Assert.Equal(["A"], detail.Inputs!.Inputs.Select(i => i.Button));
    }

    [Fact]
    public async Task Settings_ResetAll_AsksFirst()
    {
        var (_, detail) = await OpenAsync("agg23.SNES");
        var section = detail.CoreSettings!;
        section.Settings.Single(s => s.Name == "CPU Turbo").IsOn = true;
        await WaitForFileAsync("Settings/agg23.SNES/Interact/_core/interact_persist.json");

        _env.Dialogs.Answer = false;
        await section.ResetAllCommand.ExecuteAsync(null);
        Assert.True(section.Settings.Single(s => s.Name == "CPU Turbo").IsOn);

        _env.Dialogs.Answer = true;
        await section.ResetAllCommand.ExecuteAsync(null);
        Assert.False(section.Settings.Single(s => s.Name == "CPU Turbo").IsOn);
        Assert.Equal(2, _env.Dialogs.Asked.Count(a => a == "Reset all core settings?"));
    }

    [Fact]
    public async Task DisplayModes_AreSavedWhenChanged()
    {
        var (_, detail) = await OpenAsync("agg23.SNES");
        var modes = detail.DisplayModes!;
        Assert.Equal("1 of 16 on", modes.CountText);

        var mode = modes.Modes.Single(m => m.Mode.Id == 0x40);
        mode.IsEnabled = true;
        await mode.Changed;

        Assert.Contains("0x40", _env.Read("Cores/agg23.SNES/video.json"));
        Assert.Equal("2 of 16 on", modes.CountText);
    }

    [Fact]
    public async Task DisplayModes_At16_OthersCantBeTurnedOn()
    {
        var ids = string.Join(',', Enumerable.Range(0, 16).Select(i => $"{{\"id\":\"0x{Pockit.Core.Cores.DisplayMode.All[i].Id:X2}\"}}"));
        _env.Write("Cores/agg23.SNES/video.json", $$$"""{"video":{"magic":"APF_VER_1","scaler_modes":[],"display_modes":[{{{ids}}}]}}""");
        var (_, detail) = await OpenAsync("agg23.SNES");
        var modes = detail.DisplayModes!;

        Assert.Equal("16 of 16 on · Turn one off to pick another", modes.CountText);
        Assert.All(modes.Modes.Where(m => !m.IsEnabled), m => Assert.False(m.CanChange));
        Assert.All(modes.Modes.Where(m => m.IsEnabled), m => Assert.True(m.CanChange));

        var mode = modes.Modes.First(m => m.IsEnabled);
        mode.IsEnabled = false;
        await mode.Changed;

        Assert.All(modes.Modes, m => Assert.True(m.CanChange));
    }

    [Fact]
    public async Task GameBoyDisplayModes_AskFirst()
    {
        var (_, detail) = await OpenAsync("agg23.SNES");
        _env.Dialogs.Answer = false;

        var dmg = detail.DisplayModes!.Modes.Single(m => m.Mode.Id == 0x21);
        dmg.IsEnabled = true;
        await dmg.Changed;

        Assert.False(dmg.IsEnabled);
        Assert.Equal(["Turn on Original GB DMG?"], _env.Dialogs.Asked);
        Assert.DoesNotContain("0x21", _env.Read("Cores/agg23.SNES/video.json"));
    }

    [Fact]
    public async Task Releases_ShowGitHubNotesAndDownloads()
    {
        var (_, detail) = await OpenAsync("agg23.SNES");

        Assert.Equal(["v0.5.0", "v0.4.4"], detail.Releases.Select(r => r.Title));
        Assert.True(detail.Releases[0].IsLatest);
        Assert.Equal("Update", detail.Releases[0].ActionText);
        Assert.True(detail.Releases[1].IsInstalled);
        Assert.Equal("Fix: Mode 7", detail.Releases[0].Notes.Single().Text);
        Assert.Equal($"2 releases · {1234:N0} downloads", detail.ReleasesDescription);
        Assert.Contains(detail.Links, l => l.Text == "Sponsor agg23 on GitHub");
    }

    [Fact]
    public async Task Installed_ShowsTheReadme()
    {
        var (_, detail) = await OpenAsync("agg23.SNES");

        Assert.True(detail.IsReadmeVisible);
        Assert.Equal(["SNES for Analogue Pocket", "Place your ROMs in Assets/snes/common."], detail.Readme.Select(b => b.Text));
        Assert.Equal("From github.com/agg23/openfpga-snes", detail.ReadmeSource);
        Assert.Null(detail.ReadmeStatus);
    }

    [Fact]
    public async Task InstalledOutsideTheLibrary_HasNoReadme()
    {
        var (_, detail) = await OpenAsync("me.Homebrew");

        Assert.False(detail.IsReadmeVisible);
        Assert.Empty(detail.Readme);
    }

    [Fact]
    public async Task Remote_ShowsReadmeAndLicense()
    {
        var (_, detail) = await OpenAsync("jotego.jtcps2");

        Assert.False(detail.IsInstalled);
        Assert.Equal("CP System II", detail.Title);
        Assert.Equal("Install v0.9.1", detail.PrimaryActionText);
        Assert.True(detail.IsLicenseOpen);
        Assert.Equal("This core runs only with jtbeta.zip at the root of the card.", detail.LicenseMessage);
        Assert.Equal(["CP System II", "Verilog core of the Capcom CP System II."], detail.Readme.Select(b => b.Text));
        Assert.Equal("From github.com/jotego/jtcps2", detail.ReadmeSource);
        Assert.True(detail.CanHide);
        Assert.Empty(detail.Features);
    }

    [Fact]
    public async Task Install_TurnsTheRemotePageIntoAnInstalledOne()
    {
        var (_, detail) = await OpenAsync("spiritualized.GG");

        await detail.PrimaryActionCommand.ExecuteAsync(null);

        Assert.True(detail.IsInstalled);
        Assert.True(File.Exists(_env.Paths.Resolve("Cores/spiritualized.GG/core.json")));
        Assert.Null(detail.PrimaryActionText);
    }

    [Fact]
    public async Task Install_Fails_ShowsTheErrorOnThePage()
    {
        var (cores, detail) = await OpenAsync("spiritualized.GG");
        _env.Offline = true;

        await detail.PrimaryActionCommand.ExecuteAsync(null);

        Assert.True(detail.IsErrorOpen);
        Assert.Equal("Can't download spiritualized.GG", detail.ErrorTitle);
        Assert.Equal("Pockit couldn't download the release. Check your internet connection and try again.", detail.ErrorMessage);
        Assert.False(cores.IsErrorOpen);
        Assert.False(detail.IsInstalled);

        _env.Offline = false;
        await detail.PrimaryActionCommand.ExecuteAsync(null);

        Assert.False(detail.IsErrorOpen);
        Assert.True(detail.IsInstalled);
    }

    [Fact]
    public async Task Uninstall_Fails_ShowsTheErrorOnThePage()
    {
        if (!OperatingSystem.IsWindows())
        {
            return; // Only Windows, because Linux allows keeping deleted files open
        }

        var (cores, detail) = await OpenAsync("agg23.SNES");
        using (File.Open(_env.Paths.Resolve("Cores/agg23.SNES/core.json"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            await detail.UninstallCommand.ExecuteAsync(null);
        }

        Assert.True(detail.IsErrorOpen);
        Assert.Equal("Can't write to the card", detail.ErrorTitle);
        Assert.False(cores.IsErrorOpen);
    }

    [Fact]
    public async Task Uninstall_AsksFirst()
    {
        var (_, detail) = await OpenAsync("agg23.SNES");
        _env.Dialogs.Answer = false;

        await detail.UninstallCommand.ExecuteAsync(null);

        Assert.Contains("Uninstall Super Nintendo?", _env.Dialogs.Asked);
        Assert.True(Directory.Exists(_env.Paths.Core("agg23.SNES")));
        Assert.True(detail.IsInstalled);
    }

    [Fact]
    public async Task Uninstall_RemovesTheCoreButKeepsAssets()
    {
        var (cores, detail) = await OpenAsync("agg23.SNES");

        await detail.UninstallCommand.ExecuteAsync(null);

        Assert.False(Directory.Exists(_env.Paths.Core("agg23.SNES")));
        Assert.True(File.Exists(_env.Paths.Resolve("Assets/snes/common/game.sfc")));
        Assert.Equal("Uninstalled agg23.SNES", detail.Notice.Title);
        Assert.False(detail.IsInstalled); // The library still knows it, so the page offers to install it again
        Assert.Equal("Install v0.5.0", detail.PrimaryActionText);
        Assert.DoesNotContain(cores.Installed, c => c.Id == "agg23.SNES");
    }

    private async Task WaitForFileAsync(string path)
    {
        for (var i = 0; i < 50 && !File.Exists(_env.Paths.Resolve(path)); i++)
        {
            await Task.Delay(10);
        }
    }
}

using System.Text.Json.Nodes;
using Pockit.Core.Cores;
using Pockit.Core.Images;
using Pockit.Core.Storage;

namespace Pockit.Core.Tests.Cores;

public sealed class CoreFilesTests : IDisposable
{
    private const string CoreJson = """
        {"core":{"magic":"APF_VER_1",
          "metadata":{"platform_ids":["cps1","cps2"],"shortname":"CPS1","description":"Capcom","author":"jotego","version":"1.0","date_release":"2026-01-02"},
          "framework":{"version_required":"1.1","sleep_supported":true,"dock":{"supported":true,"analog_output":false},"hardware":{"link_port":false,"cartridge_adapter":-1}}}}
        """;

    private readonly TempCard _card = new();
    private readonly PocketPaths _paths;

    public CoreFilesTests()
    {
        _paths = _card.Paths;
        _card.Write("Cores/jotego.CPS1/core.json", CoreJson);
    }

    public void Dispose() => _card.Dispose();

    [Fact]
    public async Task LoadAll_ReadsCoresAndMarksBrokenOnes()
    {
        _card.Write("Cores/broken.Core/core.json", "{ not json");
        Directory.CreateDirectory(_paths.Resolve("Cores/.Trashes"));

        var cores = await InstalledCore.LoadAllAsync(_paths);

        Assert.Equal(["broken.Core", "jotego.CPS1"], cores.Select(c => c.Id));
        Assert.True(cores[0].IsBroken);
        Assert.Equal("Core", cores[0].Name);
        Assert.Equal("cps1", cores[1].Metadata.MainPlatformId);
        Assert.Equal(new CoreFeatures(true, true, false, false), cores[1].Features);
    }

    [Theory]
    [InlineData("-1", false)]
    [InlineData("\"0x80000000\"", false)]
    [InlineData("2147483648", false)]
    [InlineData("\"0xC1000000\"", false)]
    [InlineData("0", true)]
    [InlineData("\"0x01000000\"", true)]
    [InlineData("\"0x40020001\"", true)]
    public async Task CartridgeAdapter_IsOffWhenBit31IsSet(string value, bool supported)
    {
        _card.Write("Cores/jotego.CPS1/core.json", CoreJson.Replace("\"cartridge_adapter\":-1", $"\"cartridge_adapter\":{value}"));

        var core = await InstalledCore.LoadAsync(_paths, "jotego.CPS1");

        Assert.Equal(supported, core.Features.CartridgeAdapter);
    }

    [Fact]
    public async Task RequiredFiles_CombineDataSlotsAndInstanceFiles()
    {
        _card.Write("Cores/jotego.CPS1/data.json", """
            {"data":{"data_slots":[
              {"name":"Game","id":0,"required":true,"parameters":"0x113","extensions":["json"]},
              {"name":"BIOS","id":1,"required":true,"parameters":2,"filename":"bios.rom","alternate_filenames":["bios_alt.rom"]},
              {"name":"Key","id":2,"required":false,"parameters":"0x1000000","filename":"jtbeta.zip"},
              {"name":"Save","id":3,"parameters":0,"filename":"game.sav"},
              {"name":"ROM","id":4,"required":true,"parameters":"0x2"},
              {"name":"Backup","id":5,"nonvolatile":true,"parameters":2,"filename":"backup.ram"},
              {"name":"Memory card","id":6,"nonvolatile":true,"parameters":2}]}}
            """);
        _card.Write("Assets/cps1/jotego.CPS1/bios_alt.rom");
        _card.Write("Assets/cps1/jotego.CPS1/Games/sf2.json", """
            {"instance":{"data_path":"roms/","data_slots":[{"id":4,"filename":"sf2.rom"},{"id":9,"filename":"unknown.rom"},{"id":6,"filename":"sf2.mcd"}]}}
            """);
        _card.Write("Assets/cps1/jotego.CPS1/roms/sf2.rom");
        _card.Write("Assets/cps1/jotego.CPS1/_alternatives/x.json", """{"instance":{"data_slots":[{"id":4,"filename":"alt.rom"}]}}""");
        _card.Write("Assets/cps1/jotego.CPS1/notes.json", "[1,2]");

        var files = await RequiredFiles.FindAsync(_paths, "jotego.CPS1");

        Assert.Equal(
        [
            ("Assets/cps1/jotego.CPS1/bios.rom", true),
            ("Assets/cps1/jotego.CPS1/roms/sf2.rom", true),
            ("Assets/cps2/common/jtbeta.zip", false),
        ], files.Select(f => (f.RelativePath, f.IsPresent)));
        Assert.False(files[2].Required);
    }

    [Fact]
    public async Task RequiredFiles_IgnoreDataPathsOutsideTheCard()
    {
        _card.Write("Cores/jotego.CPS1/data.json", """{"data":{"data_slots":[{"name":"Game","id":0,"parameters":"0x12"},{"name":"ROM","id":4,"parameters":"0x2"}]}}""");
        _card.Write("Assets/cps1/jotego.CPS1/evil.json", """{"instance":{"data_path":"../../../../..","data_slots":[{"id":4,"filename":"x.rom"}]}}""");

        Assert.Empty(await RequiredFiles.FindAsync(_paths, "jotego.CPS1"));
    }

    [Theory]
    [InlineData("0x2")]   // Not an instance JSON slot
    [InlineData("0x10")]  // Instance JSON, but not core-specific
    public async Task RequiredFiles_ReadInstanceFilesOnlyWhenTheFirstSlotTakesThem(string firstSlotParameters)
    {
        _card.Write("Cores/jotego.CPS1/data.json", $$$"""
            {"data":{"data_slots":[
              {"name":"Game","id":0,"parameters":"{{{firstSlotParameters}}}","extensions":["json"]},
              {"name":"ROM","id":4,"parameters":"0x12"}]}}
            """);
        _card.Write("Assets/cps1/jotego.CPS1/sf2.json", """{"instance":{"data_slots":[{"id":4,"filename":"sf2.rom"}]}}""");

        Assert.Empty(await RequiredFiles.FindAsync(_paths, "jotego.CPS1"));
    }

    [Fact]
    public async Task RequiredFiles_ReadInstanceFilesFromThePlatformOfTheSlot()
    {
        _card.Write("Cores/jotego.CPS1/data.json", """
            {"data":{"data_slots":[
              {"name":"Game","id":0,"parameters":"0x1000012","extensions":["json"]},
              {"name":"ROM","id":4,"parameters":"0x1000002"}]}}
            """);
        _card.Write("Assets/cps1/jotego.CPS1/sf2.json", """{"instance":{"data_slots":[{"id":4,"filename":"sf2.rom"}]}}""");
        _card.Write("Assets/cps2/jotego.CPS1/ssf2.json", """{"instance":{"data_slots":[{"id":4,"filename":"ssf2.rom"}]}}""");

        var files = await RequiredFiles.FindAsync(_paths, "jotego.CPS1");

        Assert.Equal(["Assets/cps2/jotego.CPS1/ssf2.rom"], files.Select(f => f.RelativePath));
    }

    [Fact]
    public async Task Inputs_AreSortedByButton()
    {
        _card.Write("Cores/jotego.CPS1/input.json", """
            {"input":{"controllers":[{"type":"default","mappings":[
              {"id":20,"name":"Coin","key":"pad_btn_select"},{"id":0,"name":"Punch","key":"pad_btn_a"},{"id":9,"name":"?","key":"pad_unknown"}]}]}}
            """);

        var inputs = await CoreInputs.LoadAsync(_paths, "jotego.CPS1");

        Assert.Equal([new InputMapping(PocketButton.A, "Punch"), new InputMapping(PocketButton.Select, "Coin")], inputs);
    }

    [Fact]
    public void InputPresets_SkipDotFilesAndFolders()
    {
        _card.Write("Presets/jotego.CPS1/Input/Street Fighter.json", "{}");
        _card.Write("Presets/jotego.CPS1/Input/._Street Fighter.json", "x");
        _card.Write("Presets/jotego.CPS1/Input/.hidden/x.json", "{}");

        Assert.Equal(["Street Fighter.json"], CoreInputs.ListPresets(_paths, "jotego.CPS1"));
    }

    [Fact]
    public async Task DisplayModes_SaveKeepsTheRestOfTheFile()
    {
        _card.Write("Cores/jotego.CPS1/video.json", """
            {"video":{"magic":"APF_VER_1","scaler_modes":[{"width":384,"height":224}],"display_modes":[{"id":"0x10"},{"id":"0xE0"}]}}
            """);
        var modes = await CoreDisplayModes.LoadAsync(_paths, "jotego.CPS1");
        Assert.Equal(new HashSet<int> { 0x10, 0xE0 }, modes.Enabled);

        await modes.SaveAsync([0x40, 0x10]);

        var file = JsonNode.Parse(File.ReadAllText(modes.Path))!["video"]!;
        Assert.Equal(384, (int)file["scaler_modes"]![0]!["width"]!);
        Assert.Equal(["0x10", "0x40"], file["display_modes"]!.AsArray().Select(m => (string?)m!["id"]));
    }

    [Fact]
    public async Task DisplayModes_CreateTheFileWhenMissing()
    {
        var modes = await CoreDisplayModes.LoadAsync(_paths, "jotego.CPS1");

        await modes.SaveAsync(Enumerable.Range(0x10, 16));

        Assert.Equal(16, modes.Enabled.Count);
        var file = JsonNode.Parse(File.ReadAllText(modes.Path))!["video"]!;
        Assert.Equal("APF_VER_1", (string?)file["magic"]);
        Assert.Equal(16, file["display_modes"]!.AsArray().Count);
    }

    [Fact]
    public async Task DisplayModes_RefuseMoreThan16()
    {
        var modes = await CoreDisplayModes.LoadAsync(_paths, "jotego.CPS1");

        await Assert.ThrowsAsync<ArgumentException>(() => modes.SaveAsync(Enumerable.Range(0x10, 17)));

        Assert.False(File.Exists(modes.Path));
        Assert.Empty(modes.Enabled);
    }

    [Fact]
    public async Task DisplayModes_OverTheLimit_CanStillTurnModesOff()
    {
        var ids = string.Join(',', Enumerable.Range(0x10, 18).Select(id => $"{{\"id\":\"0x{id:X2}\"}}"));
        _card.Write("Cores/jotego.CPS1/video.json", $$$"""{"video":{"magic":"APF_VER_1","scaler_modes":[],"display_modes":[{{{ids}}}]}}""");
        var modes = await CoreDisplayModes.LoadAsync(_paths, "jotego.CPS1");
        Assert.Equal(18, modes.Enabled.Count);

        await Assert.ThrowsAsync<ArgumentException>(() => modes.SaveAsync(Enumerable.Range(0x10, 19)));
        await modes.SaveAsync(Enumerable.Range(0x10, 17));

        Assert.Equal(17, modes.Enabled.Count);
    }

    [Fact]
    public async Task Uninstall_KeepsAssetsAndSaves()
    {
        _card.Write("Presets/jotego.CPS1/Interact/a.json");
        _card.Write("Settings/jotego.CPS1/Interact/_core/interact_persist.json");
        _card.Write("Assets/cps1/jotego.CPS1/game.rom");
        _card.Write("Saves/cps1/jotego.CPS1/game.sav");

        await CoreUninstaller.UninstallAsync(_paths, "jotego.CPS1");

        Assert.False(Directory.Exists(_paths.Core("jotego.CPS1")));
        Assert.False(Directory.Exists(_paths.CorePresets("jotego.CPS1")));
        Assert.False(Directory.Exists(_paths.CoreSettings("jotego.CPS1")));
        Assert.True(File.Exists(_paths.Resolve("Assets/cps1/jotego.CPS1/game.rom")));
        Assert.True(File.Exists(_paths.Resolve("Saves/cps1/jotego.CPS1/game.sav")));
    }

    [Theory]
    [InlineData("..")]
    [InlineData("a/b")]
    [InlineData("C:")]
    public void Paths_RefuseIdsThatLeaveTheirFolder(string id)
    {
        Assert.Throws<ArgumentException>(() => _paths.Core(id));
    }

    [Fact]
    public void PocketImage_DecodesColumnsFromTheRight()
    {
        // Sample Image
        byte[] data = [0, 0, 255, 0, 100, 0, 200, 0];

        var image = PocketImage.Decode(data, 2, 2);

        Assert.Equal([155, 255, 55, 0], image.Pixels);
        Assert.Throws<InvalidDataException>(() => PocketImage.Decode(data, 3, 3));
    }
}

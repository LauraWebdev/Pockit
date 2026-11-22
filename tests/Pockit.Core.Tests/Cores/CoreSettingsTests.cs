using System.Text.Json.Nodes;
using Pockit.Core.Cores;
using Pockit.Core.Storage;

namespace Pockit.Core.Tests.Cores;

public sealed class CoreSettingsTests : IDisposable
{
    private const string CoreId = "agg23.SNES";

    private const string InteractJson = """
        {"interact":{"magic":"APF_VER_1","variables":[
          {"name":"Reset Core","id":10,"type":"action","enabled":true,"address":"0x50","value":1},
          {"name":"CPU Turbo","id":"0x0F","type":"check","persist":true,"defaultval":0,"value":1},
          {"name":"Controller","id":30,"type":"list","persist":true,"defaultval":1,
           "options":[{"name":"Gamepad","value":0},{"name":"Mouse","value":"0x10"}]},
          {"name":"Region NTSC","id":40,"type":"radio","group":1,"persist":true,"defaultval":1,"value":0},
          {"name":"Region PAL","id":41,"type":"radio","group":1,"persist":true,"defaultval":0,"value":1},
          {"name":"Volume","id":50,"type":"slider_u32","persist":true,"defaultval":"0xFFFE",
           "graphical":{"signed":true,"min":-8,"max":8,"adjust_small":1,"adjust_large":4}},
          {"name":"Not saved","id":60,"type":"check","defaultval":0,"value":1},
        ]}}
        """;

    private readonly TempDirectory _temp = new();
    private readonly PocketPaths _paths;

    public CoreSettingsTests()
    {
        _paths = new PocketPaths(_temp.Path);
        Write($"Cores/{CoreId}/interact.json", InteractJson);
    }

    public void Dispose() => _temp.Dispose();

    private void Write(string path, string content)
    {
        var full = _paths.Resolve(path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, content);
    }

    private static InteractVariable Variable(CoreSettings settings, long id) => settings.Variables.Single(v => v.Id == id);

    [Fact]
    public async Task Load_ReadsVariablesWithHexIdsAndDefaults()
    {
        var settings = await CoreSettings.LoadAsync(_paths, CoreId);

        Assert.Equal([10L, 15, 30, 40, 41, 50, 60], settings.Variables.Select(v => v.Id));
        Assert.False(Variable(settings, 10).IsEditable);
        Assert.False(Variable(settings, 60).IsEditable);
        Assert.Equal(InteractType.Slider, Variable(settings, 50).Type);
        Assert.Equal(-2, settings.GetValue(Variable(settings, 50))); // 0xFFFE as 16 bit signed
        Assert.Equal(16, Variable(settings, 30).Options[1].Value);
        Assert.Equal(1, settings.GetValue(Variable(settings, 30)));
        Assert.Equal(Path.Combine(_temp.Path, "Settings", CoreId, "Interact", "_core", "interact_persist.json"), settings.ValuesPath);
    }

    [Fact]
    public async Task SetValue_PickingARadioButtonClearsItsGroup()
    {
        var settings = await CoreSettings.LoadAsync(_paths, CoreId);

        settings.SetValue(Variable(settings, 41), 1);

        Assert.Equal(0, settings.GetValue(Variable(settings, 40)));
        Assert.Equal(1, settings.GetValue(Variable(settings, 41)));
    }

    [Fact]
    public async Task SetValue_RefusesValuesOutsideTheRange()
    {
        var settings = await CoreSettings.LoadAsync(_paths, CoreId);

        Assert.Throws<ArgumentOutOfRangeException>(() => settings.SetValue(Variable(settings, 30), 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => settings.SetValue(Variable(settings, 50), 9));
        Assert.Throws<InvalidOperationException>(() => settings.SetValue(Variable(settings, 60), 1));
    }

    [Fact]
    public async Task Save_WritesThePocketsFormatAndKeepsUnknownValues()
    {
        Write($"Settings/{CoreId}/Interact/_core/interact_persist.json",
            """{"interact_persist":{"magic":"APF_VER_1","variables":[{"id":99,"type":"check","val":1}]}}""");
        var settings = await CoreSettings.LoadAsync(_paths, CoreId);

        settings.SetValue(Variable(settings, 15), 1);
        settings.SetValue(Variable(settings, 50), -1);
        await settings.SaveAsync();

        var saved = JsonNode.Parse(await File.ReadAllTextAsync(settings.ValuesPath))!["interact_persist"]!;
        Assert.Equal("APF_VER_1", (string?)saved["magic"]);
        var values = saved["variables"]!.AsArray().ToDictionary(v => (long)v!["id"]!, v => v!);
        Assert.Equal(1, (long)values[99]["val"]!);
        Assert.Equal("check", (string?)values[15]["type"]);
        Assert.Equal(1, (long)values[15]["val"]!);
        Assert.Equal("0xFFFF", (string?)values[50]["val"]); // Hex like the default

        var reloaded = await CoreSettings.LoadAsync(_paths, CoreId);
        Assert.Equal(-1, reloaded.GetValue(Variable(reloaded, 50)));
    }

    [Fact]
    public async Task ResetAll_SavesAnEmptyList()
    {
        var settings = await CoreSettings.LoadAsync(_paths, CoreId);
        settings.SetValue(Variable(settings, 15), 1);

        settings.ResetAll();
        await settings.SaveAsync();

        var saved = JsonNode.Parse(await File.ReadAllTextAsync(settings.ValuesPath))!;
        Assert.Empty(saved["interact_persist"]!["variables"]!.AsArray());
        Assert.False(settings.HasSavedValue(Variable(settings, 15)));
    }

    [Fact]
    public async Task Presets_UseTheirOwnMenuAndAMirroredValuesFile()
    {
        Write($"Presets/{CoreId}/Interact/Games/Star Fox.json",
            """{"interact":{"variables":[{"name":"SuperFX Turbo","id":16,"type":"check","persist":true,"defaultval":1,"value":1}]}}""");
        Write($"Presets/{CoreId}/Interact/.hidden/x.json", "{}");

        Assert.Equal(["Games/Star Fox.json"], CoreSettings.ListPresets(_paths, CoreId));

        var settings = await CoreSettings.LoadAsync(_paths, CoreId, "Games/Star Fox.json");

        Assert.Equal([16L], settings.Variables.Select(v => v.Id));
        Assert.Equal(Path.Combine(_temp.Path, "Settings", CoreId, "Interact", "Games", "Star Fox.json"), settings.ValuesPath);
    }

    [Fact]
    public async Task Presets_CantLeaveTheirFolder()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => CoreSettings.LoadAsync(_paths, CoreId, "../../Cores/x/interact.json"));
    }
}

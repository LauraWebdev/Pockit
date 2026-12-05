using Pockit.Core.Api;
using Pockit.Core.Cores;

namespace Pockit.Core.Tests.Cores;

public sealed class CoreCatalogClientTests : IDisposable
{
    // Snapshot from the API
    private const string CoresJson = """
        {"data":[
          {"id":"jotego.jtcps1",
           "repository":{"platform":"github","owner":"jotego","name":"jtbin",
             "funding":{"github":["https://github.com/sponsors/jotego"],"patreon":"https://www.patreon.com/jotego","custom":["http://insecure.test"]}},
           "releases":[
             {"download_url":"https://example.test/jtcps1-new.zip","requires_license":true,
              "core":{"metadata":{"platform_ids":["jtcps1","jtpatreon"],"version":"e379464","date_release":"2026-12-04"},
                      "framework":{"version_required":"2.2","sleep_supported":false,"dock":{"supported":true,"analog_output":false},"hardware":{"link_port":false}}},
              "data":{"data_slots":[
                {"name":"Arcade Game","parameters":{"core_specific_file":true,"instance_json":true,"platform_index":0},"extensions":["json"]},
                {"name":"Beta key","filename":"jtbeta.zip","parameters":{"core_specific_file":false,"instance_json":false,"platform_index":1}}]},
              "updaters":{"previous":[{"author":"jotego","shortname":"jtcps1_old","platform_id":"jtcps1"}],"license":{"filename":"jtbeta.zip"},"declare_ai":["Claude Code",""]}},
             {"download_url":"http://example.test/insecure.zip","requires_license":false,
              "core":{"metadata":{"platform_ids":["jtcps1"],"version":"old"}},"data":{"data_slots":[]},"updaters":null}
           ]},
          {"id":"agg23.SNES","repository":{"platform":"github","owner":"agg23","name":"openfpga-snes","funding":null},
           "releases":[{"download_url":"https://example.test/snes.zip","requires_license":false,
              "core":{"metadata":{"platform_ids":["snes"],"version":"0.4.4"},"framework":{"version_required":"1.1","sleep_supported":true,"dock":{"supported":true,"analog_output":true},"hardware":{"link_port":false}}},
              "data":{"data_slots":[]},"updaters":null}]},
          {"id":"nobody.NoReleases","repository":{"platform":"github","owner":"n","name":"n"},"releases":[]},
          null
        ]}
        """;

    private readonly TempDirectory _temp = new();
    private readonly CoreCatalogClient _client;

    public CoreCatalogClientTests()
    {
        var handler = new StubHttpHandler(_ => StubHttpHandler.Json(CoresJson));
        _client = new CoreCatalogClient(new CachedApiClient(handler.CreateClient(), new ApiCache(_temp.Path), new ManualTimeProvider(DateTimeOffset.UtcNow)));
    }

    public void Dispose() => _temp.Dispose();

    [Fact]
    public async Task GetCores_SkipsCoresWithoutInstallableReleases()
    {
        var cores = (await _client.GetCoresAsync()).Value;

        Assert.Equal(["agg23.SNES", "jotego.jtcps1"], cores.Select(c => c.Id));
        Assert.Single(cores[1].Releases);
    }

    [Fact]
    public async Task GetCores_ReadsReleaseDetails()
    {
        var core = (await _client.GetCoresAsync()).Value.Single(c => c.Id == "jotego.jtcps1");

        Assert.Equal("jotego", core.Author);
        Assert.Equal("jtcps1", core.Name);
        Assert.Equal("e379464", core.Latest.Version);
        Assert.True(core.Latest.RequiresLicense);
        Assert.Equal(new DateOnly(2026, 12, 4), core.Latest.Metadata.ReleaseDate);
        Assert.Equal(new Pockit.Core.Storage.FirmwareVersion(2, 2), core.Latest.Framework.RequiredFirmware);
        Assert.Equal(["jotego.jtcps1_old"], core.Replaces);
        Assert.Equal(["Claude Code"], core.DeclaredAi);
        Assert.Equal(1, core.Latest.RequiredFileCount);
        Assert.Equal(new SlotParameters(true, true, 0), core.Latest.DataSlots[0].Parameters);
        Assert.Equal(1, core.Latest.DataSlots[1].Parameters.PlatformIndex);
    }

    [Fact]
    public async Task GetCores_ReadsRepositoryAndOnlyHttpsSponsorLinks()
    {
        var core = (await _client.GetCoresAsync()).Value.Single(c => c.Id == "jotego.jtcps1");

        Assert.Equal(new Uri("https://github.com/jotego/jtbin"), core.Repository.Url);
        Assert.Equal([new Uri("https://github.com/sponsors/jotego"), new Uri("https://www.patreon.com/jotego")], core.Repository.SponsorLinks);
    }

    [Fact]
    public void AuthorImageUrl_EscapesTheId()
    {
        Assert.Equal("https://openfpga-library.github.io/analogue-pocket/assets/images/authors/Mazamars312.PC%20Engine%20CD.png", CoreCatalogClient.AuthorImageUrl("Mazamars312.PC Engine CD").AbsoluteUri);
    }
}

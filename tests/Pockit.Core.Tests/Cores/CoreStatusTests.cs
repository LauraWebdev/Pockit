using Pockit.Core.Cores;
using Pockit.Core.Storage;

namespace Pockit.Core.Tests.Cores;

public class CoreStatusTests
{
    private static InstalledCore Installed(string id, string version, string? firmware = null) =>
        new(id, new CoreMetadata { Version = version }, new CoreFramework { VersionRequired = firmware }, null);

    private static CatalogCore Catalog(string id, string version, string? firmware = null, bool license = false, params string[] replaces) =>
        new(id, new CoreRepository("github", "o", "r", null),
        [
            new CoreRelease(new Uri("https://example.test/a.zip"), license, new CoreMetadata { Version = version },
                new CoreFramework { VersionRequired = firmware }, [],
                new CoreUpdaters { Previous = replaces.Select(r => new CoreReference(r.Split('.')[0], r.Split('.')[1], null)).ToArray() }),
        ]);

    [Theory]
    [InlineData("1.0", "1.1", true)]
    [InlineData("1.1", "1.1", false)]
    [InlineData("1.1", "v1.1", false)]
    [InlineData("v1.1", "1.1", false)]
    [InlineData("1.1", "", false)]
    [InlineData(null, "1.1", false)]
    public void IsUpdate_IgnoresPrefixes(string? installed, string? latest, bool expected)
    {
        Assert.Equal(expected, CoreStatus.IsUpdate(installed, latest));
    }

    [Fact]
    public void ForInstalled_CombinesHints()
    {
        var installed = new[] { Installed("a.Old", "1.0", firmware: "2.5"), Installed("b.Core_Analogizer", "1.0"), Installed("c.Own", "1.0") };
        var catalog = new[] { Catalog("a.Old", "1.1", license: true), Catalog("a.New", "2.0", null, false, "a.Old"), Catalog("b.Core_Analogizer", "1.0") };

        var status = CoreStatus.ForInstalled(installed, catalog, new FirmwareVersion(2, 4)).ToDictionary(s => s.Core.Id);

        Assert.Equal(CoreHints.UpdateAvailable | CoreHints.Replaced | CoreHints.NeedsNewerFirmware | CoreHints.RequiresLicense, status["a.Old"].Hints);
        Assert.Equal("a.New", status["a.Old"].ReplacedBy);
        Assert.Equal(CoreHints.Analogizer, status["b.Core_Analogizer"].Hints);
        Assert.Null(status["c.Own"].Catalog);
        Assert.Equal(CoreHints.None, status["c.Own"].Hints);
    }

    [Fact]
    public void ForAvailable_SkipsInstalledAndHiddenCores()
    {
        var catalog = new[] { Catalog("a.One", "1"), Catalog("b.Two", "1", firmware: "9.0"), Catalog("c.Three", "1") };

        var available = CoreStatus.ForAvailable([Installed("a.One", "1")], catalog, new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "C.THREE" },
            new FirmwareVersion(2, 0));

        var core = Assert.Single(available);
        Assert.Equal("b.Two", core.Core.Id);
        Assert.Equal(CoreHints.NeedsNewerFirmware, core.Hints);
    }

    [Fact]
    public void ForInstalled_SkipsTheFirmwareCheckWithoutADevice()
    {
        var status = CoreStatus.ForInstalled([Installed("a.One", "1", firmware: "9.0")], [], device: null);

        Assert.Equal(CoreHints.None, status[0].Hints);
    }
}

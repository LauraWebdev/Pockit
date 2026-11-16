using Pockit.Core.Settings;

namespace Pockit.Core.Tests.Settings;

public class AppSettingsTests
{
    [Fact]
    public async Task Store_RoundTripsTheTheme()
    {
        using var temp = new TempDirectory();
        var store = new AppSettingsStore(Path.Combine(temp.Path, "sub", "settings.json"));

        await store.SaveAsync(new AppSettings { Theme = AppTheme.Dark });

        Assert.Equal(AppTheme.Dark, store.Load().Theme);
        Assert.Contains("\"dark\"", await File.ReadAllTextAsync(store.FilePath));
    }

    [Fact]
    public void Store_GivesDefaultsForAMissingFile()
    {
        using var temp = new TempDirectory();

        Assert.Equal(AppTheme.System, new AppSettingsStore(Path.Combine(temp.Path, "none.json")).Load().Theme);
    }

    [Theory]
    [InlineData("{ nope")]
    [InlineData("""{ "theme": "purple" }""")]
    [InlineData("""{ "theme": 7 }""")]
    public async Task Store_GivesDefaultsForADamagedFile(string json)
    {
        using var temp = new TempDirectory();
        var path = Path.Combine(temp.Path, "settings.json");
        await File.WriteAllTextAsync(path, json);

        Assert.Equal(AppTheme.System, new AppSettingsStore(path).Load().Theme);
    }
}

using Pockit.Core.Api;
using Pockit.Core.GitHub;
using Pockit.Core.Net;
using Pockit.Core.Updates;

namespace Pockit.Core.Tests.Updates;

public sealed class AppUpdateClientTests : IDisposable
{
    private const string LatestUrl = "https://api.github.com/repos/LauraWebdev/Pockit/releases/latest";

    private readonly TempDirectory _temp = new();
    private readonly ManualTimeProvider _time = new(DateTimeOffset.UtcNow);
    private StubHttpHandler _handler = new(_ => StubHttpHandler.Json(Release()));

    public void Dispose() => _temp.Dispose();

    private static string Release(string tag = "v1.1.0", string digest = "\"sha256:ab12\"") => $$"""
        {"name":"Pockit {{tag}}","tag_name":"{{tag}}","published_at":"2026-12-23T10:00:00Z","body":"New","html_url":"https://github.com/LauraWebdev/Pockit/releases/tag/{{tag}}","assets":[
          {{string.Join(",", new[] { "linux-x86_64.AppImage", "linux-x86_64.flatpak", "win-x64-portable.zip", "win-x64-setup.exe" }.Select(end =>
              $$"""{"name":"Pockit-{{tag[1..]}}-{{end}}","browser_download_url":"https://github.com/dl/{{end}}","size":61,"digest":{{digest}},"download_count":3}"""))}}
        ]}
        """;

    private AppUpdateClient Client(PackageKind kind = PackageKind.WindowsInstaller) => new(
        new GitHubClient(new CachedApiClient(_handler.CreateClient(), new ApiCache(_temp.Path), _time), () => null),
        new AppInstallation(kind, "Pockit"), new AppVersion(1, 0, 0));

    [Theory]
    [InlineData(PackageKind.WindowsInstaller, "win-x64-setup.exe")]
    [InlineData(PackageKind.WindowsPortable, "win-x64-portable.zip")]
    [InlineData(PackageKind.AppImage, "linux-x86_64.AppImage")]
    [InlineData(PackageKind.Flatpak, "linux-x86_64.flatpak")]
    public async Task Check_FindsTheFileForThePackage(PackageKind kind, string end)
    {
        var update = (await Client(kind).CheckAsync()).Update;

        Assert.Equal(new AppVersion(1, 1, 0), update!.Version);
        Assert.Equal(new AppUpdateFile($"Pockit-1.1.0-{end}", new Uri($"https://github.com/dl/{end}"), 61, new FileChecksum(ChecksumKind.Sha256, "ab12")), update.File);
    }

    [Theory]
    [InlineData("v1.0.0")]
    [InlineData("nightly")]
    public async Task Check_IgnoresVersionsThatAreNotNewer(string tag)
    {
        _handler = new StubHttpHandler(_ => StubHttpHandler.Json(Release(tag)));

        Assert.Null((await Client().CheckAsync()).Update);
    }

    [Fact]
    public async Task FileWithoutAChecksum_IsNotOffered()
    {
        _handler = new StubHttpHandler(_ => StubHttpHandler.Json(Release(digest: "null")));

        var update = (await Client().CheckAsync()).Update;

        Assert.NotNull(update);
        Assert.Null(update.File);
    }

    [Fact]
    public async Task Refresh_AsksGitHubAgain()
    {
        await Client().CheckAsync();
        await Client().CheckAsync();
        Assert.Equal(1, _handler.RequestsTo(LatestUrl));

        await Client().CheckAsync(refresh: true);
        Assert.Equal(2, _handler.RequestsTo(LatestUrl));
    }
}

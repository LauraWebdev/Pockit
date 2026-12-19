using Avalonia.Headless.XUnit;
using Pockit.Core.Cores;
using Pockit.Core.Images;
using Pockit.Core.Storage;

namespace Pockit.App.Tests;

public sealed class CoreImagesTests : IDisposable
{
    private readonly CoresTestEnvironment _env = new();

    public void Dispose() => _env.Dispose();

    private PocketPaths OtherCard()
    {
        var paths = new PocketPaths(Path.Combine(_env.Paths.Root, "..", "other card"));
        Directory.CreateDirectory(paths.Root);
        return paths;
    }

    [AvaloniaFact]
    public async Task Icon_IsKeptPerCard()
    {
        var images = _env.Services.Images;
        _env.WriteBytes("Cores/agg23.SNES/icon.bin", new byte[PocketImage.IconSize * PocketImage.IconSize * 2]);

        Assert.NotNull(await images.GetAsync(_env.Paths, "agg23.SNES", installed: true));
        Assert.Null(await images.GetAsync(OtherCard(), "agg23.SNES", installed: true));
        Assert.Same(await images.GetAsync(_env.Paths, "agg23.SNES", installed: true), await images.GetAsync(_env.Paths, "agg23.SNES", installed: true));
    }

    [AvaloniaFact]
    public async Task PlatformBanner_IsKeptPerCard()
    {
        var images = _env.Services.Images;
        _env.WriteBytes("Platforms/_images/snes.bin", CoresTestEnvironment.PlatformBanner());

        Assert.NotNull(await images.GetPlatformAsync(_env.Paths, "snes"));
        Assert.Null(await images.GetPlatformAsync(OtherCard(), "snes"));
    }

    [AvaloniaFact]
    public async Task Forget_ReadsTheIconOfThatCardAgain()
    {
        var images = _env.Services.Images;
        Assert.Null(await images.GetAsync(_env.Paths, "agg23.SNES", installed: true));
        _env.WriteBytes("Cores/agg23.SNES/icon.bin", new byte[PocketImage.IconSize * PocketImage.IconSize * 2]);
        Assert.Null(await images.GetAsync(_env.Paths, "agg23.SNES", installed: true));

        images.Forget(_env.Paths, "agg23.SNES");

        Assert.NotNull(await images.GetAsync(_env.Paths, "agg23.SNES", installed: true));
    }

    [AvaloniaFact]
    public async Task FailedDownload_IsTriedAgain()
    {
        var images = _env.Services.Images;
        var url = CoreCatalogClient.AuthorImageUrl("agg23.SNES").ToString();
        _env.Offline = true;
        Assert.Null(await images.GetAsync(_env.Paths, "agg23.SNES", installed: false));
        var failed = _env.Handler.RequestsTo(url);

        _env.Offline = false;
        Assert.Null(await images.GetAsync(_env.Paths, "agg23.SNES", installed: false));

        Assert.True(_env.Handler.RequestsTo(url) > failed);
    }

    [AvaloniaFact]
    public async Task MissingPicture_IsAskedForOnce()
    {
        var images = _env.Services.Images;
        var url = CoreCatalogClient.AuthorImageUrl("agg23.SNES").ToString();

        Assert.Null(await images.GetAsync(_env.Paths, "agg23.SNES", installed: false));
        var asked = _env.Handler.RequestsTo(url);
        Assert.Null(await images.GetAsync(_env.Paths, "agg23.SNES", installed: false));

        Assert.True(asked > 0);
        Assert.Equal(asked, _env.Handler.RequestsTo(url));
    }
}

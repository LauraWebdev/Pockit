using System.Security.Cryptography;
using System.Text;
using Pockit.Core.Net;
using Pockit.Core.Updates;

namespace Pockit.Core.Tests.Updates;

public sealed class AppUpdaterTests : IDisposable
{
    private static readonly byte[] NewApp = Encoding.UTF8.GetBytes("new app");
    private static readonly byte[] NewZip = TestZip.Create(("Pockit.App.exe", NewApp));

    private readonly TempDirectory _temp = new();
    private StubHttpHandler _handler = new(_ => StubHttpHandler.Bytes(NewApp));

    public AppUpdaterTests()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(AppPath)!);
        File.WriteAllText(AppPath, "old app");
    }

    private string AppPath => Path.Combine(_temp.Path, "app", "Pockit.App.exe");

    private string Updates => Path.Combine(_temp.Path, "updates");

    public void Dispose() => _temp.Dispose();

    private AppUpdater Updater(PackageKind kind) => new(new FileDownloader(_handler.CreateClient()), new AppInstallation(kind, AppPath), Updates);

    private static AppUpdate Update(string? sha256 = null) => new(new AppVersion(1, 1, 0), null, AppUpdateClient.LatestReleasePage,
        new AppUpdateFile("Pockit.bin", new Uri("https://github.com/dl/Pockit.bin"), NewApp.Length, new FileChecksum(ChecksumKind.Sha256, sha256 ?? Convert.ToHexStringLower(SHA256.HashData(NewApp)))));

    private string Save(byte[] data)
    {
        var path = Path.Combine(_temp.Path, "download");
        File.WriteAllBytes(path, data);
        return path;
    }

    [Fact]
    public async Task Download_IsKeptForTheNextTry()
    {
        var path = await Updater(PackageKind.AppImage).DownloadAsync(Update());

        Assert.Equal(path, await Updater(PackageKind.AppImage).DownloadAsync(Update()));
        Assert.Equal(NewApp, await File.ReadAllBytesAsync(path));
        Assert.Equal(1, _handler.TotalRequests);
    }

    [Fact]
    public async Task WrongChecksum_LeavesNoFile()
    {
        await Assert.ThrowsAsync<ChecksumMismatchException>(() => Updater(PackageKind.AppImage).DownloadAsync(Update(new string('0', 64))));

        Assert.Empty(Directory.GetFiles(Updates, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task DamagedEarlierDownload_IsDownloadedAgain()
    {
        var path = await Updater(PackageKind.AppImage).DownloadAsync(Update());
        await File.WriteAllTextAsync(path, "damaged");

        await Updater(PackageKind.AppImage).DownloadAsync(Update());

        Assert.Equal(NewApp, await File.ReadAllBytesAsync(path));
    }

    [Fact]
    public void Portable_IsReplacedByTheAppInTheZip()
    {
        var start = Updater(PackageKind.WindowsPortable).Install(Save(NewZip));

        Assert.Equal(AppPath, start.FileName);
        Assert.Equal(NewApp, File.ReadAllBytes(AppPath));
        Assert.Equal("old app", File.ReadAllText(AppPath + ".old"));
        Assert.False(File.Exists(AppPath + ".new"));
    }

    [Fact]
    public void ZipWithoutTheApp_KeepsTheOldVersion()
    {
        var zip = Save(TestZip.Create(("readme.txt", "x")));

        Assert.Throws<InvalidDataException>(() => Updater(PackageKind.WindowsPortable).Install(zip));

        Assert.Equal("old app", File.ReadAllText(AppPath));
        Assert.Single(Directory.GetFiles(Path.GetDirectoryName(AppPath)!));
    }

    [Fact]
    public void AppImage_IsReplacedAndExecutable()
    {
        var start = Updater(PackageKind.AppImage).Install(Save(NewApp));

        Assert.Equal(AppPath, start.FileName);
        Assert.DoesNotContain("APPIMAGE", start.Environment.Keys);
        Assert.Equal(NewApp, File.ReadAllBytes(AppPath));
        Assert.Single(Directory.GetFiles(Path.GetDirectoryName(AppPath)!));
        if (!OperatingSystem.IsWindows())
        {
            Assert.True(File.GetUnixFileMode(AppPath).HasFlag(UnixFileMode.UserExecute));
        }
    }

    [Fact]
    public void CleanUp_KeepsDownloadsOfNewerVersions()
    {
        File.WriteAllText(AppPath + ".old", "x");
        foreach (var name in (string[])["1.0.0", "1.1.0", "1.2.0", "other"])
        {
            Directory.CreateDirectory(Path.Combine(Updates, name));
        }

        Updater(PackageKind.WindowsPortable).CleanUp(new AppVersion(1, 1, 0));

        Assert.False(File.Exists(AppPath + ".old"));
        Assert.Equal(["1.2.0", "other"], Directory.GetDirectories(Updates).Select(Path.GetFileName).Order());
    }
}

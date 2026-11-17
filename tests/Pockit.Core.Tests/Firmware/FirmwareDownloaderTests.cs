using System.Net;
using System.Security.Cryptography;
using Pockit.Core.Firmware;

namespace Pockit.Core.Tests.Firmware;

public sealed class FirmwareDownloaderTests : IDisposable
{
    private static readonly byte[] Firmware = Enumerable.Range(0, 200_000).Select(i => (byte)(i % 251)).ToArray();

    private readonly TempDirectory _temp = new();

    public void Dispose() => _temp.Dispose();

    private static FirmwareDetails Details(string? md5 = null, string fileName = "pocket_firmware_3_0.bin") => new(
        "3.0", new Uri("https://assets.analogue.co/firmware/pocket_firmware_3_0.bin"),
        md5 ?? Convert.ToHexStringLower(MD5.HashData(Firmware)), fileName, "0.2MB", string.Empty);

    private static FirmwareDownloader Downloader(Func<HttpRequestMessage, HttpResponseMessage>? respond = null) =>
        new(new StubHttpHandler(respond ?? (_ => StubHttpHandler.Bytes(Firmware))).CreateClient());

    [Fact]
    public async Task Download_WritesTheCheckedFileIntoTheRoot()
    {
        var reports = new List<DownloadProgress>();

        var path = await Downloader().DownloadAsync(Details(), _temp.Path, new SyncProgress(reports.Add));

        Assert.Equal(Path.Combine(_temp.Path, "pocket_firmware_3_0.bin"), path);
        Assert.Equal(Firmware, await File.ReadAllBytesAsync(path));
        Assert.Equal([path], Directory.GetFiles(_temp.Path));
        Assert.Equal(new DownloadProgress(Firmware.Length, Firmware.Length), reports[^1]);
        Assert.Equal(0, reports[0].BytesReceived);
    }

    [Fact]
    public async Task Download_IgnoresTheCaseOfTheChecksum()
    {
        var md5 = Convert.ToHexString(MD5.HashData(Firmware)); // upper case

        await Downloader().DownloadAsync(Details(md5), _temp.Path);

        Assert.True(File.Exists(Path.Combine(_temp.Path, "pocket_firmware_3_0.bin")));
    }

    [Fact]
    public async Task WrongChecksum_LeavesNothingOnTheCard()
    {
        await Assert.ThrowsAsync<FirmwareChecksumException>(() =>
            Downloader().DownloadAsync(Details(md5: new string('0', 32)), _temp.Path));

        Assert.Empty(Directory.GetFileSystemEntries(_temp.Path));
    }

    [Fact]
    public async Task WrongChecksum_KeepsAnOlderFileWithTheSameName()
    {
        var existing = Path.Combine(_temp.Path, "pocket_firmware_3_0.bin");
        await File.WriteAllTextAsync(existing, "older");

        await Assert.ThrowsAsync<FirmwareChecksumException>(() =>
            Downloader().DownloadAsync(Details(md5: new string('0', 32)), _temp.Path));

        Assert.Equal("older", await File.ReadAllTextAsync(existing));
    }

    [Fact]
    public async Task ServerError_ThrowsAndLeavesNothing()
    {
        await Assert.ThrowsAsync<HttpRequestException>(() =>
            Downloader(_ => StubHttpHandler.Status(HttpStatusCode.NotFound)).DownloadAsync(Details(), _temp.Path));

        Assert.Empty(Directory.GetFileSystemEntries(_temp.Path));
    }

    [Fact]
    public async Task Cancel_LeavesNothing()
    {
        using var cancel = new CancellationTokenSource();
        var progress = new SyncProgress(p =>
        {
            if (p.BytesReceived > 0)
            {
                cancel.Cancel();
            }
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Downloader().DownloadAsync(Details(), _temp.Path, progress, cancel.Token));

        Assert.Empty(Directory.GetFileSystemEntries(_temp.Path));
    }

    [Theory]
    [InlineData("../pocket_firmware_3_0.bin")]
    [InlineData("firmware.bin")]
    public async Task UnsafeFileName_IsRefusedBeforeDownloading(string fileName)
    {
        var handler = new StubHttpHandler(_ => StubHttpHandler.Bytes(Firmware));

        await Assert.ThrowsAsync<ArgumentException>(() =>
            new FirmwareDownloader(handler.CreateClient()).DownloadAsync(Details(fileName: fileName), _temp.Path));

        Assert.Equal(0, handler.TotalRequests);
    }

    /// <summary>Reports on the calling thread, unlike <see cref="Progress{T}"/></summary>
    private sealed class SyncProgress(Action<DownloadProgress> report) : IProgress<DownloadProgress>
    {
        public void Report(DownloadProgress value) => report(value);
    }
}

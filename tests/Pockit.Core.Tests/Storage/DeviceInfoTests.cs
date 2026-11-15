using Pockit.Core.Storage;

namespace Pockit.Core.Tests.Storage;

public class DeviceInfoTests
{
    // Analogue_Pocket.json from a real Pocket
    private const string RealPocketJson = """
        {
          "product": "Analogue Pocket",
          "firmware": {
            "runtime": {
              "name": "1.0",
              "byte": 183,
              "build_date": "2022-10-09"
            }
          }
        }
        """;

    [Fact]
    public void Parse_ReadsARealPocketFile()
    {
        var info = DeviceInfo.Parse(RealPocketJson);

        Assert.Equal("Analogue Pocket", info.Product);
        Assert.Equal("1.0", info.FirmwareName);
        Assert.Equal(new FirmwareVersion(1, 1, 7), info.FirmwareVersion);
        Assert.Equal("1.1-beta-7", info.FirmwareVersion.ToString());
        Assert.Equal(new DateOnly(2022, 10, 9), info.FirmwareBuildDate);
    }

    [Fact]
    public void Parse_ReadsAReleaseFirmware()
    {
        var info = DeviceInfo.Parse("""{ "firmware": { "runtime": { "name": "2.5", "byte": 37, "build_date": "2023-01-01" } } }""");

        Assert.Equal("2.5", info.FirmwareVersion.ToString());
    }

    [Fact]
    public void Parse_OnlyNeedsTheRuntimeByte()
    {
        var info = DeviceInfo.Parse("""{ "firmware": { "runtime": { "byte": 37 } } }""");

        Assert.Null(info.Product);
        Assert.Null(info.FirmwareName);
        Assert.Null(info.FirmwareBuildDate);
        Assert.Equal(new FirmwareVersion(2, 5), info.FirmwareVersion);
    }

    [Fact]
    public void Parse_IgnoresUnknownFields()
    {
        var info = DeviceInfo.Parse("""{ "product": "Analogue Pocket", "serial": "X", "firmware": { "runtime": { "byte": 37, "extra": [1, 2] }, "bootloader": { "byte": 1 } } }""");

        Assert.Equal(new FirmwareVersion(2, 5), info.FirmwareVersion);
    }

    [Theory]
    [InlineData("2022/10/09")]
    [InlineData("yesterday")]
    [InlineData("")]
    public void Parse_TreatsAnUnreadableBuildDateAsUnknown(string buildDate)
    {
        var info = DeviceInfo.Parse($$"""{ "firmware": { "runtime": { "byte": 37, "build_date": "{{buildDate}}" } } }""");

        Assert.Null(info.FirmwareBuildDate);
    }

    [Theory]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("not json")]
    public void Parse_RejectsInvalidJson(string json)
    {
        var exception = Assert.Throws<InvalidDataException>(() => DeviceInfo.Parse(json, "X:/Analogue_Pocket.json"));

        Assert.Contains("X:/Analogue_Pocket.json", exception.Message);
        Assert.Contains("not valid JSON", exception.Message);
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("42")]
    [InlineData("{}")]
    [InlineData("""{ "firmware": null }""")]
    [InlineData("""{ "firmware": {} }""")]
    [InlineData("""{ "firmware": { "runtime": "2.5" } }""")]
    [InlineData("""{ "firmware": { "runtime": {} } }""")]
    [InlineData("""{ "firmware": { "runtime": { "byte": "37" } } }""")]
    [InlineData("""{ "firmware": { "runtime": { "byte": 37.5 } } }""")]
    [InlineData("""{ "firmware": { "runtime": { "byte": null } } }""")]
    [InlineData("""{ "firmware": { "runtime": { "byte": 256 } } }""")]
    [InlineData("""{ "firmware": { "runtime": { "byte": -1 } } }""")]
    public void Parse_RejectsFilesWithoutAUsableFirmwareByte(string json)
    {
        var exception = Assert.Throws<InvalidDataException>(() => DeviceInfo.Parse(json, "X:/Analogue_Pocket.json"));

        Assert.Contains("X:/Analogue_Pocket.json", exception.Message);
    }

    [Fact]
    public async Task LoadAsync_ReadsTheFileFromTheRoot()
    {
        using var root = new TempDirectory();
        await File.WriteAllTextAsync(Path.Combine(root.Path, DeviceInfo.FileName), RealPocketJson);

        var info = await DeviceInfo.LoadAsync(root.Path);

        Assert.Equal(new FirmwareVersion(1, 1, 7), info.FirmwareVersion);
    }

    [Fact]
    public async Task LoadAsync_ThrowsWhenTheFileIsMissing()
    {
        using var root = new TempDirectory();

        await Assert.ThrowsAsync<FileNotFoundException>(() => DeviceInfo.LoadAsync(root.Path));
    }

    [Fact]
    public async Task LoadAsync_ThrowsWhenTheRootIsGone()
    {
        using var root = new TempDirectory();
        var missingRoot = Path.Combine(root.Path, "unplugged");

        await Assert.ThrowsAsync<DirectoryNotFoundException>(() => DeviceInfo.LoadAsync(missingRoot));
    }

    [Fact]
    public async Task LoadAsync_PutsThePathInParseErrors()
    {
        using var root = new TempDirectory();
        var path = Path.Combine(root.Path, DeviceInfo.FileName);
        await File.WriteAllTextAsync(path, "{}");

        var exception = await Assert.ThrowsAsync<InvalidDataException>(() => DeviceInfo.LoadAsync(root.Path));

        Assert.Contains(path, exception.Message);
    }

    [Fact]
    public async Task LoadAsync_HonoursCancellation()
    {
        using var root = new TempDirectory();
        await File.WriteAllTextAsync(Path.Combine(root.Path, DeviceInfo.FileName), RealPocketJson);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => DeviceInfo.LoadAsync(root.Path, cancellation.Token));
    }
}

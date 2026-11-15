using Pockit.Core.Storage;

namespace Pockit.Core.Tests.Storage;

public class PocketFolderTests
{
    private const string DeviceJson = """{ "product": "Analogue Pocket", "firmware": { "runtime": { "name": "2.5", "byte": 37, "build_date": "2023-01-01" } } }""";

    private static void MakePocketFolder(string root, string json = DeviceJson)
    {
        File.WriteAllText(Path.Combine(root, DeviceInfo.FileName), json);
        Directory.CreateDirectory(Path.Combine(root, "Assets"));
        Directory.CreateDirectory(Path.Combine(root, "Cores"));
    }

    [Fact]
    public async Task CheckAsync_AcceptsAPocketRoot()
    {
        using var temp = new TempDirectory();
        MakePocketFolder(temp.Path);

        var check = await PocketFolder.CheckAsync(temp.Path);

        Assert.True(check.IsValid);
        Assert.Equal(PocketFolderProblem.None, check.Problem);
        Assert.Equal(new FirmwareVersion(2, 5), check.Device!.FirmwareVersion);
    }

    [Fact]
    public async Task CheckAsync_ReportsAMissingFolderAsNotFound()
    {
        using var temp = new TempDirectory();

        var check = await PocketFolder.CheckAsync(Path.Combine(temp.Path, "gone"));

        Assert.False(check.IsValid);
        Assert.Equal(PocketFolderProblem.NotFound, check.Problem);
    }

    [Fact]
    public async Task CheckAsync_ReportsAFolderWithoutDeviceFile()
    {
        using var temp = new TempDirectory();
        Directory.CreateDirectory(Path.Combine(temp.Path, "Assets"));
        Directory.CreateDirectory(Path.Combine(temp.Path, "Cores"));

        var check = await PocketFolder.CheckAsync(temp.Path);

        Assert.Equal(PocketFolderProblem.MissingDeviceFile, check.Problem);
    }

    [Fact]
    public async Task CheckAsync_ReportsAnEmptyFolderAsMissingDeviceFile()
    {
        using var temp = new TempDirectory();

        var check = await PocketFolder.CheckAsync(temp.Path);

        Assert.Equal(PocketFolderProblem.MissingDeviceFile, check.Problem);
    }

    [Theory]
    [InlineData("Assets")]
    [InlineData("Cores")]
    public async Task CheckAsync_NamesTheMissingRequiredFolder(string missing)
    {
        using var temp = new TempDirectory();
        MakePocketFolder(temp.Path);
        Directory.Delete(Path.Combine(temp.Path, missing));

        var check = await PocketFolder.CheckAsync(temp.Path);

        Assert.Equal(PocketFolderProblem.MissingFolders, check.Problem);
        Assert.Equal([missing], check.MissingFolders);
    }

    [Fact]
    public async Task CheckAsync_ReportsADamagedDeviceFile()
    {
        using var temp = new TempDirectory();
        MakePocketFolder(temp.Path, "{ not json");

        var check = await PocketFolder.CheckAsync(temp.Path);

        Assert.Equal(PocketFolderProblem.InvalidDeviceFile, check.Problem);
        Assert.NotNull(check.Detail);
        Assert.Null(check.Device);
    }

    [Fact]
    public async Task CheckAsync_ReturnsTheFullPath()
    {
        using var temp = new TempDirectory();
        MakePocketFolder(temp.Path);

        var check = await PocketFolder.CheckAsync(Path.Combine(temp.Path, "Cores", ".."));

        Assert.Equal(Path.GetFullPath(temp.Path), check.Path);
    }
}

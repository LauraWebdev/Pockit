using Pockit.Core.Storage;

namespace Pockit.Core.Tests.Storage;

public class StorageLocationTests
{
    [Theory]
    [InlineData("ANALOGUE", "POCKET SD")]
    [InlineData("Analogue ", "Pocket SD ")]
    public void Classify_RecognisesThePocketInUsbMode(string vendor, string product)
    {
        Assert.Equal(StorageKind.UsbDevice, StorageLocation.Classify(isDriveRoot: true, vendor, product));
    }

    [Theory]
    [InlineData("Generic-", "SD/MMC")] // normal SD card
    [InlineData(null, null)]
    [InlineData("ANALOGUE", "SOMETHING ELSE")]
    public void Classify_TreatsOtherDrivesAsSdCards(string? vendor, string? product)
    {
        Assert.Equal(StorageKind.SdCard, StorageLocation.Classify(isDriveRoot: true, vendor, product));
    }

    [Fact]
    public void Classify_AFolderIsAlwaysAFolder()
    {
        Assert.Equal(StorageKind.Folder, StorageLocation.Classify(isDriveRoot: false, "ANALOGUE", "POCKET SD"));
    }

    [Fact]
    public void Detect_ASubfolderIsAFolder()
    {
        using var temp = new TempDirectory();

        Assert.Equal(StorageKind.Folder, StorageLocation.Detect(temp.Path));
    }

    [Fact]
    public void Detect_TheSystemDriveIsNotAPocket()
    {
        var root = Path.GetPathRoot(Path.GetTempPath())!;

        Assert.Equal(StorageKind.SdCard, StorageLocation.Detect(root));
    }
}

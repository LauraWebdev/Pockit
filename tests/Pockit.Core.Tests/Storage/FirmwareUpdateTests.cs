using Pockit.Core.Storage;

namespace Pockit.Core.Tests.Storage;

public class FirmwareUpdateTests
{
    [Fact]
    public void Discover_ReturnsNoCandidatesForAnEmptyRoot()
    {
        using var root = new TempDirectory();

        var updates = FirmwareUpdate.Discover(root.Path);

        Assert.Empty(updates);
    }

    [Fact]
    public void Discover_ThrowsWhenTheRootDoesNotExist()
    {
        using var root = new TempDirectory();
        var missingRoot = Path.Combine(root.Path, "unplugged");

        Assert.Throws<DirectoryNotFoundException>(() => FirmwareUpdate.Discover(missingRoot));
    }

    [Fact]
    public void Discover_ReturnsMatchingRootFilesInDeterministicOrder()
    {
        using var root = new TempDirectory();
        var betaTwo = Path.Combine(root.Path, "pocket_firmware_1_1_beta_2.bin");
        var betaThree = Path.Combine(root.Path, "POCKET_FIRMWARE_1_1_BETA_3.BIN");
        var release = Path.Combine(root.Path, "pocket_firmware_2_0.bin");
        File.WriteAllText(betaTwo, "candidate");
        File.WriteAllText(betaThree, "candidate");
        File.WriteAllText(release, "candidate");
        File.WriteAllText(Path.Combine(root.Path, "other_firmware_2_0.bin"), "not a candidate");
        File.WriteAllText(Path.Combine(root.Path, "pocket_firmware_2_0.txt"), "not a binary");
        var nested = Directory.CreateDirectory(Path.Combine(root.Path, "nested"));
        File.WriteAllText(Path.Combine(nested.FullName, "pocket_firmware_3_0.bin"), "nested candidate");

        var updates = FirmwareUpdate.Discover(root.Path);

        Assert.Equal(
            new[] { betaTwo, betaThree, release }.Select(path => Path.GetFullPath(path)),
            updates.Select(update => update.FilePath));
        Assert.Equal(
            new FirmwareVersion?[]
            {
                new FirmwareVersion(1, 1, 2),
                new FirmwareVersion(1, 1, 3),
                new FirmwareVersion(2, 0)
            },
            updates.Select(update => update.Version));
    }

    [Fact]
    public void Discover_MapsPublishedBetaAndLeavesUnsupportedNamesUnknown()
    {
        using var root = new TempDirectory();
        var knownNames = new[]
        {
            "pocket_firmware_1_1_beta_2.bin",
            "pocket_firmware_1_1_beta_3.bin",
            "pocket_firmware_1_1_beta_4.bin",
            "pocket_firmware_1_1_beta_5.bin",
            "pocket_firmware_1_1_beta_6.bin"
        };
        var unknownNames = new[]
        {
            "pocket_firmware_1_1_beta_1.bin",
            "pocket_firmware_1_1_beta_7.bin",
            "pocket_firmware_1_1_beta_999999999999999999999.bin",
            "pocket_firmware_999999999999999999999_1.bin",
            "pocket_firmware_1_0_A.bin",
            "pocket_firmware_1_0_B.bin"
        };
        foreach (var fileName in knownNames.Concat(unknownNames))
        {
            File.WriteAllText(Path.Combine(root.Path, fileName), "candidate");
        }

        var updates = FirmwareUpdate.Discover(root.Path).ToDictionary(update => Path.GetFileName(update.FilePath)!);

        Assert.Equal(new FirmwareVersion(1, 1, 6), updates["pocket_firmware_1_1_beta_6.bin"].Version);
        foreach (var fileName in unknownNames)
        {
            Assert.Null(updates[fileName].Version);
        }
    }

    [Theory]
    [InlineData("2.6", "2.5", true)]
    [InlineData("1.1-beta-7", "1.1-beta-6", true)]
    [InlineData("1.1", "1.1-beta-7", true)]
    [InlineData("1.1-beta-6", "1.1", false)]
    [InlineData("2.5", "2.5", false)]
    public void IsNewerThan_ComparesNumericAndBetaVersions(string candidateVersion, string installedVersion, bool expected)
    {
        var update = new FirmwareUpdate("candidate.bin", FirmwareVersionTests.Version(candidateVersion));
        var installed = FirmwareVersionTests.Version(installedVersion);

        Assert.Equal(expected, update.IsNewerThan(installed));
    }

    [Fact]
    public void IsNewerThan_ReturnsUnknownWhenTheFilenameVersionIsUnknown()
    {
        var update = new FirmwareUpdate("candidate.bin", null);

        Assert.Null(update.IsNewerThan(FirmwareVersionTests.Version("2.5")));
    }
}
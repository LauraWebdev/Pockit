using Pockit.Core.Storage;

namespace Pockit.Core.Tests.Storage;

public class FirmwareVersionTests
{
    internal static FirmwareVersion Version(string text)
    {
        Assert.True(FirmwareVersion.TryParse(text, out var version), $"'{text}' is not a firmware version");
        return version;
    }

    [Theory]
    [InlineData(0x25, "2.5")]
    [InlineData(0x05, "0.5")]  // single hex digit: major is 0
    [InlineData(0x2A, "2.10")] // a hex digit above 9 is still one number
    public void FromRuntimeByte_DecodesReleaseVersions(int runtimeByte, string expected)
    {
        var version = FirmwareVersion.FromRuntimeByte(runtimeByte);

        Assert.Equal(expected, version.ToString());
        Assert.Null(version.Beta);
    }

    [Theory]
    [InlineData(0xB7, 7)]
    [InlineData(0xBF, 15)]
    public void FromRuntimeByte_DecodesBetaVersions(int runtimeByte, int expectedBeta)
    {
        var version = FirmwareVersion.FromRuntimeByte(runtimeByte);

        Assert.Equal(new FirmwareVersion(1, 1, expectedBeta), version);
        Assert.Equal($"1.1-beta-{expectedBeta}", version.ToString());
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0x100)]
    public void FromRuntimeByte_RejectsValuesOutsideAByte(int runtimeByte)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => FirmwareVersion.FromRuntimeByte(runtimeByte));
    }

    [Theory]
    [InlineData("2.5", 2, 5, null)]
    [InlineData("2.10", 2, 10, null)]
    [InlineData("1.1-beta-7", 1, 1, 7)]
    [InlineData(" 2.5 ", 2, 5, null)]
    public void TryParse_AcceptsVersionStrings(string text, int major, int minor, int? beta)
    {
        Assert.True(FirmwareVersion.TryParse(text, out var version));
        Assert.Equal(new FirmwareVersion(major, minor, beta), version);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("2")]
    [InlineData("v2.5")]
    [InlineData("2.5.1")]
    [InlineData("1.1-beta")]
    [InlineData("99999999999.0")]
    public void TryParse_RejectsInvalidStrings(string? text)
    {
        Assert.False(FirmwareVersion.TryParse(text, out _));
    }

    [Theory]
    [InlineData("2_5", 2, 5, null)]
    [InlineData("1_1_beta_6", 1, 1, 6)]
    [InlineData("1_1_BETA_6", 1, 1, 6)]
    public void TryParseFileVersion_AcceptsFileNameVersions(string text, int major, int minor, int? beta)
    {
        Assert.True(FirmwareVersion.TryParseFileVersion(text, out var version));
        Assert.Equal(new FirmwareVersion(major, minor, beta), version);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("2.5")]
    [InlineData(" 2_5")]
    [InlineData("2_5_1")]
    [InlineData("1_1-beta-6")]
    public void TryParseFileVersion_RejectsOtherText(string? text)
    {
        Assert.False(FirmwareVersion.TryParseFileVersion(text, out _));
    }

    [Theory]
    [InlineData(0x25)]
    [InlineData(0xB7)]
    public void ToString_RoundTripsThroughParse(int runtimeByte)
    {
        var version = FirmwareVersion.FromRuntimeByte(runtimeByte);

        Assert.Equal(version, Version(version.ToString()));
    }

    [Fact]
    public void Equality_DetectsWhetherAnUpdateIsAvailable()
    {
        var onDevice = FirmwareVersion.FromRuntimeByte(0x25);

        Assert.Equal(Version("2.5"), onDevice);
        Assert.NotEqual(Version("2.6"), onDevice);
        Assert.NotEqual(Version("1.1"), FirmwareVersion.FromRuntimeByte(0xB7));
    }

    [Theory]
    [InlineData("2.5", "2.5", true)]  // exactly the required version
    [InlineData("3.0", "2.9", true)]  // newer major beats older minor
    [InlineData("2.10", "2.9", true)] // numeric comparison
    [InlineData("2.4", "2.5", false)]
    [InlineData("1.1-beta-7", "1.1", true)] // beta is newer than stable
    public void MeetsRequirement_ComparesMajorAndMinor(string device, string required, bool expected)
    {
        Assert.Equal(expected, Version(device).MeetsRequirement(Version(required)));
    }

    [Theory]
    [InlineData("2.5", "2.5", 0)]
    [InlineData("2.10", "2.9", 1)]
    [InlineData("1.1", "1.1-beta-7", 1)]  // the release comes after its betas
    [InlineData("1.1-beta-6", "1.1-beta-7", -1)]
    public void CompareTo_OrdersVersions(string left, string right, int expected)
    {
        Assert.Equal(expected, Math.Sign(Version(left).CompareTo(Version(right))));
        Assert.Equal(-expected, Math.Sign(Version(right).CompareTo(Version(left))));
    }
}

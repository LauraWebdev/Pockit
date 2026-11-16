using Pockit.Core.Storage;

namespace Pockit.Core.Tests.Storage;

public class FirmwareVersionTests
{
    [Theory]
    [InlineData(0x25, "2.5")]
    [InlineData(0x13, "1.3")]
    [InlineData(0x20, "2.0")]
    [InlineData(0x10, "1.0")]
    [InlineData(0x05, "0.5")]  // single hex digit: major is 0
    [InlineData(0x2A, "2.10")] // a hex digit above 9 is still one number
    public void FromRuntimeByte_DecodesReleaseVersions(int runtimeByte, string expected)
    {
        var version = FirmwareVersion.FromRuntimeByte(runtimeByte);

        Assert.Equal(expected, version.ToString());
        Assert.False(version.IsBeta);
    }

    [Theory]
    [InlineData(0xB7, 7)]
    [InlineData(0xB0, 0)]
    [InlineData(0xBF, 15)]
    public void FromRuntimeByte_DecodesBetaVersions(int runtimeByte, int expectedBeta)
    {
        var version = FirmwareVersion.FromRuntimeByte(runtimeByte);

        Assert.Equal(new FirmwareVersion(1, 1, expectedBeta), version);
        Assert.True(version.IsBeta);
        Assert.Equal($"1.1-beta-{expectedBeta}", version.ToString());
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0x100)]
    [InlineData(int.MaxValue)]
    public void FromRuntimeByte_RejectsValuesOutsideAByte(int runtimeByte)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => FirmwareVersion.FromRuntimeByte(runtimeByte));
    }

    [Theory]
    [InlineData("2.5", 2, 5, null)]
    [InlineData("1.1", 1, 1, null)]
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
    [InlineData("")]
    [InlineData("2")]
    [InlineData("2.")]
    [InlineData("v2.5")]
    [InlineData("2.5.1")]
    [InlineData("-1.5")]
    [InlineData("1.1-beta")]
    [InlineData("1.1-rc-1")]
    [InlineData("99999999999.0")]
    public void TryParse_RejectsInvalidStrings(string? text)
    {
        Assert.False(FirmwareVersion.TryParse(text, out _));
    }

    [Fact]
    public void Parse_ThrowsFormatExceptionNamingTheInput()
    {
        var exception = Assert.Throws<FormatException>(() => FirmwareVersion.Parse("banana"));
        Assert.Contains("banana", exception.Message);
    }

    [Theory]
    [InlineData(0x25)]
    [InlineData(0xB7)]
    [InlineData(0x00)]
    public void ToString_RoundTripsThroughParse(int runtimeByte)
    {
        var version = FirmwareVersion.FromRuntimeByte(runtimeByte);

        Assert.Equal(version, FirmwareVersion.Parse(version.ToString()));
    }

    [Fact]
    public void Equality_DetectsWhetherAnUpdateIsAvailable()
    {
        var onDevice = FirmwareVersion.FromRuntimeByte(0x25);

        Assert.Equal(FirmwareVersion.Parse("2.5"), onDevice);
        Assert.NotEqual(FirmwareVersion.Parse("2.6"), onDevice);
        Assert.NotEqual(FirmwareVersion.Parse("1.1"), FirmwareVersion.FromRuntimeByte(0xB7));
    }

    [Theory]
    [InlineData("2.5", "2.5", true)]  // exactly the required version
    [InlineData("2.5", "2.4", true)]  // newer minor
    [InlineData("3.0", "2.9", true)]  // newer major beats older minor
    [InlineData("2.10", "2.9", true)] // numeric comparison
    [InlineData("2.4", "2.5", false)]
    [InlineData("1.9", "2.0", false)]
    [InlineData("1.1-beta-7", "1.1", true)] // beta is newer than stable
    [InlineData("1.1-beta-7", "1.2", false)]
    public void MeetsRequirement_ComparesMajorAndMinor(string device, string required, bool expected)
    {
        Assert.Equal(expected, FirmwareVersion.Parse(device).MeetsRequirement(FirmwareVersion.Parse(required)));
    }

    [Theory]
    [InlineData("2.5", "2.5", 0)]
    [InlineData("2.6", "2.5", 1)]
    [InlineData("2.10", "2.9", 1)]
    [InlineData("3.0", "2.9", 1)]
    [InlineData("1.1", "1.1-beta-7", 1)]  // the release comes after its betas
    [InlineData("1.1-beta-6", "1.1-beta-7", -1)]
    public void CompareTo_OrdersVersions(string left, string right, int expected)
    {
        Assert.Equal(expected, Math.Sign(FirmwareVersion.Parse(left).CompareTo(FirmwareVersion.Parse(right))));
        Assert.Equal(-expected, Math.Sign(FirmwareVersion.Parse(right).CompareTo(FirmwareVersion.Parse(left))));
    }
}

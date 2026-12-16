using Pockit.Core.Storage;

namespace Pockit.Core.Tests.Storage;

public class CardWriterTests
{
    private const int Megabyte = 1024 * 1024;

    [Fact]
    public async Task Write_CopiesTheContentAndCountsItInSteps()
    {
        using var temp = new TempDirectory();
        var content = new byte[3 * Megabyte + 17];
        new Random(1).NextBytes(content);
        var path = Path.Combine(temp.Path, "bitstream.rbf_r");
        var writer = new CardWriter();
        var steps = new List<long>();

        await writer.WriteAsync(new MemoryStream(content), path, () => steps.Add(writer.BytesWritten));

        Assert.Equal(content, await File.ReadAllBytesAsync(path));
        Assert.Equal(content.Length, writer.BytesWritten);
        Assert.True(steps.Count > 1);
        Assert.Equal(steps.Order(), steps);
        Assert.Equal(content.Length, steps[^1]);
    }

    [Fact]
    public async Task Write_KeepsCountingOverSeveralFiles()
    {
        using var temp = new TempDirectory();
        var writer = new CardWriter();

        await writer.WriteAsync(new MemoryStream(new byte[10]), Path.Combine(temp.Path, "a.json"));
        await writer.WriteAsync(new MemoryStream([]), Path.Combine(temp.Path, "empty.bin"));
        await writer.WriteAsync(new MemoryStream(new byte[5]), Path.Combine(temp.Path, "b.json"));

        Assert.Equal(15, writer.BytesWritten);
        Assert.True(File.Exists(Path.Combine(temp.Path, "empty.bin")));
        Assert.Null(writer.Speed.BytesPerSecond);
    }

    [Fact]
    public async Task Write_StopsWhenCancelled()
    {
        using var temp = new TempDirectory();
        using var cancel = new CancellationTokenSource();
        var writer = new CardWriter();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            writer.WriteAsync(new MemoryStream(new byte[3 * Megabyte]), Path.Combine(temp.Path, "big.bin"), cancel.Cancel, cancel.Token));

        Assert.True(writer.BytesWritten < 3 * Megabyte);
    }

    [Fact]
    public void Speed_IsUnknownUntilASecondWasMeasured()
    {
        var speed = new WriteSpeed();

        speed.Add(Megabyte, TimeSpan.FromMilliseconds(400));

        Assert.Null(speed.BytesPerSecond);
        Assert.False(speed.IsSlow);

        speed.Add(Megabyte, TimeSpan.FromMilliseconds(600));

        Assert.Equal(2.0 * Megabyte, speed.BytesPerSecond);
        Assert.False(speed.IsSlow);
    }

    [Fact]
    public void Speed_IsSlowBelowTheLimit()
    {
        var speed = new WriteSpeed();

        speed.Add(256 * 1024, TimeSpan.FromSeconds(2));

        Assert.Equal(128 * 1024, speed.BytesPerSecond);
        Assert.True(speed.IsSlow);
    }

    [Fact]
    public void Speed_FollowsTheLastSeconds()
    {
        var speed = new WriteSpeed();
        for (var i = 0; i < 5; i++)
        {
            speed.Add(100_000, TimeSpan.FromSeconds(1));
        }

        for (var i = 0; i < 5; i++)
        {
            speed.Add(4_000_000, TimeSpan.FromSeconds(1));
        }

        Assert.Equal(4_000_000, speed.BytesPerSecond);
        Assert.False(speed.IsSlow);
    }

    [Fact]
    public void Speed_IgnoresSmallWrites()
    {
        var speed = new WriteSpeed();

        speed.Add(1000, TimeSpan.FromSeconds(3));

        Assert.Null(speed.BytesPerSecond);
    }
}

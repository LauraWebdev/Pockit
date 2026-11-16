using Pockit.Core.Storage;

namespace Pockit.Core.Tests.Storage;

public class ConnectedPocketsTests
{
    [Fact]
    public void Scan_FindsRootsWithADeviceFile()
    {
        using var pocket = new TempDirectory();
        using var other = new TempDirectory();
        File.WriteAllText(Path.Combine(pocket.Path, DeviceInfo.FileName), "{}");

        var found = ConnectedPockets.Scan([pocket.Path, other.Path], _ => StorageKind.UsbDevice, _ => "POCKET");

        var single = Assert.Single(found);
        Assert.Equal(pocket.Path, single.RootPath);
        Assert.Equal(StorageKind.UsbDevice, single.Kind);
        Assert.Equal("POCKET", single.VolumeLabel);
    }

    [Fact]
    public void Scan_SkipsRootsThatFail()
    {
        using var pocket = new TempDirectory();
        File.WriteAllText(Path.Combine(pocket.Path, DeviceInfo.FileName), "{}");

        var found = ConnectedPockets.Scan([pocket.Path], _ => throw new IOException("pulled out"), _ => null);

        Assert.Empty(found);
    }

    [Fact]
    public void Watcher_RaisesChangedOnlyWhenTheListChanges()
    {
        IReadOnlyList<ConnectedPocket> next = [];
        using var watcher = new ConnectedPocketWatcher(TimeSpan.FromHours(1), () => next);
        var raised = new List<IReadOnlyList<ConnectedPocket>>();
        watcher.Changed += (_, list) => raised.Add(list);

        watcher.Poll(); // empty
        next = [new ConnectedPocket(@"E:\", StorageKind.UsbDevice, null)];
        watcher.Poll(); // connected
        watcher.Poll(); // unchanged
        next = [];
        watcher.Poll(); // disconnected

        Assert.Equal(2, raised.Count);
        Assert.Single(raised[0]);
        Assert.Empty(raised[1]);
        Assert.Empty(watcher.Current);
    }
}

namespace Pockit.Core.Storage;

/// <summary>A Pocket SD card or a Pocket in USB mode that is connected right now</summary>
/// <param name="RootPath">The drive root, eg <c>E:\</c></param>
/// <param name="Kind"><see cref="StorageKind.SdCard"/> or <see cref="StorageKind.UsbDevice"/></param>
/// <param name="VolumeLabel">The drive's label or <see langword="null"/></param>
public sealed record ConnectedPocket(string RootPath, StorageKind Kind, string? VolumeLabel);

/// <summary>Finds connected drives that have <c>Analogue_Pocket.json</c> in their root</summary>
public static class ConnectedPockets
{
    public static IReadOnlyList<ConnectedPocket> Scan() => Scan(CandidateRoots(), StorageLocation.Detect, GetVolumeLabel);

    public static IReadOnlyList<ConnectedPocket> Scan(IEnumerable<string> roots, Func<string, StorageKind> detect, Func<string, string?> volumeLabel)
    {
        var found = new List<ConnectedPocket>();
        foreach (var root in roots)
        {
            try
            {
                if (!File.Exists(Path.Combine(root, DeviceInfo.FileName)))
                {
                    continue;
                }

                var kind = detect(root);
                found.Add(new ConnectedPocket(root, kind == StorageKind.Folder ? StorageKind.SdCard : kind, volumeLabel(root)));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
            {
            }
        }

        return found;
    }

    /// <summary>Removable drives that aren't network drives</summary>
    private static IEnumerable<string> CandidateRoots()
    {
        foreach (var drive in DriveInfo.GetDrives())
        {
            bool candidate;
            try
            {
                candidate = drive.DriveType == DriveType.Removable && drive.IsReady;
            }
            catch (IOException)
            {
                candidate = false;
            }

            if (candidate)
            {
                yield return drive.RootDirectory.FullName;
            }
        }
    }

    private static string? GetVolumeLabel(string root)
    {
        try
        {
            var label = new DriveInfo(root).VolumeLabel;
            return string.IsNullOrWhiteSpace(label) ? null : label;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }
}

/// <summary>
/// Scans for connected devices in the background and raises <see cref="Changed"/> when one connects or disconnects.
/// </summary>
public sealed class ConnectedPocketWatcher : IDisposable
{
    private readonly TimeSpan _interval;
    private readonly Func<IReadOnlyList<ConnectedPocket>> _scan;
    private readonly Lock _gate = new();
    private Timer? _timer;
    private int _polling;

    public ConnectedPocketWatcher(TimeSpan interval, Func<IReadOnlyList<ConnectedPocket>>? scan = null)
    {
        _interval = interval;
        _scan = scan ?? ConnectedPockets.Scan;
    }

    public event EventHandler<IReadOnlyList<ConnectedPocket>>? Changed;

    public IReadOnlyList<ConnectedPocket> Current { get; private set; } = [];

    public void Start()
    {
        lock (_gate)
        {
            _timer ??= new Timer(_ => Poll(), null, TimeSpan.Zero, _interval);
        }
    }

    /// <summary>Scans once and raises <see cref="Changed"/> if the result is different from last scan</summary>
    public void Poll()
    {
        if (Interlocked.Exchange(ref _polling, 1) == 1)
        {
            return; // scan still in progress
        }

        try
        {
            var found = _scan();
            if (found.SequenceEqual(Current))
            {
                return;
            }

            Current = found;
            Changed?.Invoke(this, found);
        }
        finally
        {
            Volatile.Write(ref _polling, 0);
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _timer?.Dispose();
            _timer = null;
        }
    }
}

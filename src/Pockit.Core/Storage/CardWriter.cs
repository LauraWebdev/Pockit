using System.Diagnostics;

namespace Pockit.Core.Storage;

/// <summary>The write speed of the card</summary>
public sealed class WriteSpeed
{
    public const double SlowBytesPerSecond = 1_500_000;

    public const int SmallestSample = 64 * 1024;

    private static readonly TimeSpan Window = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan Shortest = TimeSpan.FromSeconds(1);

    private readonly Queue<(long Bytes, TimeSpan Time)> _samples = new();
    private long _bytes;
    private TimeSpan _time;

    public double? BytesPerSecond => _time >= Shortest ? _bytes / _time.TotalSeconds : null;

    public bool IsSlow => BytesPerSecond < SlowBytesPerSecond;

    /// <param name="bytes">Bytes that reached the card</param>
    /// <param name="time">How long writing them took</param>
    public void Add(long bytes, TimeSpan time)
    {
        if (bytes < SmallestSample || time <= TimeSpan.Zero)
        {
            return;
        }

        _samples.Enqueue((bytes, time));
        _bytes += bytes;
        _time += time;
        while (_samples.Count > 1 && _time - _samples.Peek().Time >= Window)
        {
            var oldest = _samples.Dequeue();
            _bytes -= oldest.Bytes;
            _time -= oldest.Time;
        }
    }
}

/// <summary>
/// Writes files in chunks, forcing flushing the write
/// </summary>
public sealed class CardWriter
{
    private const int BufferSize = 64 * 1024;
    private const int SmallestChunk = WriteSpeed.SmallestSample;
    private const int LargestChunk = 4 * 1024 * 1024;

    private static readonly TimeSpan FastFlush = TimeSpan.FromMilliseconds(100);
    private static readonly TimeSpan SlowFlush = TimeSpan.FromMilliseconds(400);
    private static readonly TimeSpan LongestWait = TimeSpan.FromMilliseconds(500);

    private int _chunk = 256 * 1024;

    public long BytesWritten { get; private set; }

    public WriteSpeed Speed { get; } = new();

    /// <summary>Writes <paramref name="source"/> to <paramref name="path"/></summary>
    /// <param name="flushed">Called for every flush</param>
    /// <exception cref="IOException">The file can't be written</exception>
    /// <exception cref="UnauthorizedAccessException">The file can't be written</exception>
    /// <exception cref="OperationCanceledException">Cancelled</exception>
    public async Task WriteAsync(Stream source, string path, Action? flushed = null, CancellationToken cancellationToken = default)
    {
        await using var target = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, bufferSize: 0, useAsync: true);
        var buffer = new byte[BufferSize];
        long pending = 0;
        var writing = TimeSpan.Zero;
        var lastFlush = Stopwatch.GetTimestamp();

        int read;
        while ((read = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
        {
            var started = Stopwatch.GetTimestamp();
            await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
            writing += Stopwatch.GetElapsedTime(started);
            pending += read;

            if (pending >= _chunk || Stopwatch.GetElapsedTime(lastFlush) >= LongestWait)
            {
                await FlushAsync(target, pending, writing, cancellationToken).ConfigureAwait(false);
                flushed?.Invoke();
                pending = 0;
                writing = TimeSpan.Zero;
                lastFlush = Stopwatch.GetTimestamp();
            }
        }

        await FlushAsync(target, pending, writing, cancellationToken).ConfigureAwait(false);
        flushed?.Invoke();

        cancellationToken.ThrowIfCancellationRequested();
    }

    private async Task FlushAsync(FileStream target, long bytes, TimeSpan writing, CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();

        await Task.Run(() => target.Flush(flushToDisk: true), cancellationToken).ConfigureAwait(false);
        var time = writing + Stopwatch.GetElapsedTime(started);

        BytesWritten += bytes;
        Speed.Add(bytes, time);
        if (bytes >= _chunk)
        {
            _chunk = time < FastFlush ? Math.Min(_chunk * 2, LargestChunk)
                : time > SlowFlush ? Math.Max(_chunk / 2, SmallestChunk)
                : _chunk;
        }
    }
}

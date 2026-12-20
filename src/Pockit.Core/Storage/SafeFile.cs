namespace Pockit.Core.Storage;

/// <summary>
/// Writes a file into a temp file next to it first and moves it in place when done, so a failed write keeps the old file
/// </summary>
public static class SafeFile
{
    private const string TempExtension = ".pockit-tmp";

    /// <summary>Writes <paramref name="path"/> so it is flushed</summary>
    /// <param name="overwrite">Replace an existing file</param>
    /// <exception cref="IOException">The file can't be written</exception>
    /// <exception cref="UnauthorizedAccessException">The folder can't be written</exception>
    public static Task WriteAsync(string path, Func<Stream, Task> write, bool overwrite = true)
    {
        return WriteThroughTempAsync(path, async temp =>
        {
            await using var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, useAsync: true);
            await write(stream).ConfigureAwait(false);

            // Force the device to write the file now
            stream.Flush(flushToDisk: true);
        }, overwrite);
    }

    /// <summary>Lets <paramref name="writeTemp"/> create a temp file, then moves it to <paramref name="path"/></summary>
    /// <param name="writeTemp">The temp path. Throwing leaves <paramref name="path"/></param>
    /// <param name="overwrite">Replace an existing file. When <see langword="false"/> an existing file is kept</param>
    /// <exception cref="IOException">The file can't be written</exception>
    /// <exception cref="UnauthorizedAccessException">The folder can't be written</exception>
    public static async Task WriteThroughTempAsync(string path, Func<string, Task> writeTemp, bool overwrite = true)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
        Directory.CreateDirectory(directory);

        var temp = Path.Combine(directory, $".{Path.GetFileName(path)}.{Guid.NewGuid():N}{TempExtension}");
        try
        {
            await writeTemp(temp).ConfigureAwait(false);
            File.Move(temp, path, overwrite);
        }
        finally
        {
            TryDelete(temp);
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Trace.TraceWarning($"Couldn't delete {path}: {e.Message}");
        }
    }
}

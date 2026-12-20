using Pockit.Core.Storage;

namespace Pockit.Core.Tests.Storage;

public class SafeFileTests
{
    [Fact]
    public async Task Write_CreatesTheFolderAndTheFile()
    {
        using var temp = new TempDirectory();
        var path = Path.Combine(temp.Path, "Settings", "a.json");

        await SafeFile.WriteAsync(path, stream => stream.WriteAsync("new"u8.ToArray()).AsTask());

        Assert.Equal("new", await File.ReadAllTextAsync(path));
        Assert.Equal([path], Directory.GetFiles(Path.GetDirectoryName(path)!));
    }

    [Fact]
    public async Task Write_ReplacesAnExistingFile()
    {
        using var temp = new TempDirectory();
        var path = Path.Combine(temp.Path, "a.json");
        await File.WriteAllTextAsync(path, "old content");

        await SafeFile.WriteAsync(path, stream => stream.WriteAsync("new"u8.ToArray()).AsTask());

        Assert.Equal("new", await File.ReadAllTextAsync(path));
    }

    [Fact]
    public async Task FailedWrite_KeepsTheOldFileAndNoTempFile()
    {
        using var temp = new TempDirectory();
        var path = Path.Combine(temp.Path, "a.json");
        await File.WriteAllTextAsync(path, "old");

        await Assert.ThrowsAsync<IOException>(() => SafeFile.WriteAsync(path, async stream =>
        {
            await stream.WriteAsync("half"u8.ToArray());
            throw new IOException("The card was removed.");
        }));

        Assert.Equal("old", await File.ReadAllTextAsync(path));
        Assert.Equal([path], Directory.GetFiles(temp.Path));
    }

    [Fact]
    public async Task WithoutOverwrite_AnExistingFileStays()
    {
        using var temp = new TempDirectory();
        var path = Path.Combine(temp.Path, "a.sav");
        await File.WriteAllTextAsync(path, "old");

        await Assert.ThrowsAsync<IOException>(() => SafeFile.WriteAsync(path, stream => stream.WriteAsync("new"u8.ToArray()).AsTask(), overwrite: false));

        Assert.Equal("old", await File.ReadAllTextAsync(path));
        Assert.Equal([path], Directory.GetFiles(temp.Path));
    }

    [Fact]
    public async Task ThroughTemp_WritesAHiddenFileNextToTheTarget()
    {
        using var temp = new TempDirectory();
        var path = Path.Combine(temp.Path, "core.json");
        string? tempPath = null;

        await SafeFile.WriteThroughTempAsync(path, written =>
        {
            tempPath = written;
            return File.WriteAllTextAsync(written, "{}");
        });

        Assert.Equal(temp.Path, Path.GetDirectoryName(tempPath));
        Assert.StartsWith(".core.json.", Path.GetFileName(tempPath));
        Assert.Equal("{}", await File.ReadAllTextAsync(path));
        Assert.False(File.Exists(tempPath));
    }
}

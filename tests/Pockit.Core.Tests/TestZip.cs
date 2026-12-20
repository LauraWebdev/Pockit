using System.IO.Compression;
using System.Text;

namespace Pockit.Core.Tests;

public static class TestZip
{
    public static byte[] Create(params (string Path, byte[] Data)[] files)
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (path, data) in files)
            {
                using var entry = zip.CreateEntry(path).Open();
                entry.Write(data);
            }
        }

        return stream.ToArray();
    }

    public static byte[] Create(params (string Path, string Content)[] files) =>
        Create(files.Select(f => (f.Path, Encoding.UTF8.GetBytes(f.Content))).ToArray());
}

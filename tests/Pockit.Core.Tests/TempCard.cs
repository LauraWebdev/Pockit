using System.Text;
using Pockit.Core.Storage;

namespace Pockit.Core.Tests;

/// <summary>Creates a card for tests, is removed at the end</summary>
public sealed class TempCard : IDisposable
{
    private readonly TempDirectory _temp = new();

    public TempCard(string? folder = null)
    {
        Paths = new PocketPaths(folder is null ? _temp.Path : System.IO.Path.Combine(_temp.Path, folder));
    }

    public string Path => _temp.Path;

    public PocketPaths Paths { get; }

    /// <summary>Writes a file on the card</summary>
    /// <returns>The full path</returns>
    public string Write(string path, string content = "x") => Write(path, Encoding.UTF8.GetBytes(content));

    /// <inheritdoc cref="Write(string, string)"/>
    public string Write(string path, byte[] data) => WriteFile(Paths.Resolve(path), data);

    /// <summary>Writes a file in the temp folder</summary>
    /// <returns>The full path</returns>
    public string WriteInTemp(string path, string content) => WriteInTemp(path, Encoding.UTF8.GetBytes(content));

    /// <inheritdoc cref="WriteInTemp(string, string)"/>
    public string WriteInTemp(string path, byte[] data) => WriteFile(System.IO.Path.Combine(_temp.Path, path.Replace('/', System.IO.Path.DirectorySeparatorChar)), data);

    public string Read(string path) => File.ReadAllText(Paths.Resolve(path));

    public void Dispose() => _temp.Dispose();

    private static string WriteFile(string full, byte[] data)
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full)!);
        File.WriteAllBytes(full, data);
        return full;
    }
}

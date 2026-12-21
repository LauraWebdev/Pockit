namespace Pockit.Core.Storage;

/// <summary>Keeps paths inside a folder</summary>
public static class SafePath
{
    /// <summary>Joins a path</summary>
    /// <returns>The full path</returns>
    /// <exception cref="ArgumentException">The path leaves the folder, or is the folder itself</exception>
    public static string Combine(string folder, string relativePath)
    {
        var normalized = relativePath.Replace('\\', '/').Replace('/', Path.DirectorySeparatorChar);
        var full = Path.GetFullPath(Path.Combine(folder, normalized));
        if (!IsInside(folder, full))
        {
            throw new ArgumentException($"'{relativePath}' is outside of {folder}.", nameof(relativePath));
        }

        return full;
    }

    /// <summary>True when <paramref name="path"/> is below <paramref name="folder"/>, but not the folder itself</summary>
    public static bool IsInside(string folder, string path)
    {
        var root = Path.GetFullPath(folder);
        if (!Path.EndsInDirectorySeparator(root))
        {
            root += Path.DirectorySeparatorChar;
        }

        var full = Path.GetFullPath(path);
        return full.Length > root.Length && full.StartsWith(root, StringComparison.OrdinalIgnoreCase);
    }
}

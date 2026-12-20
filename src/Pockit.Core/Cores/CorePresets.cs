using Pockit.Core.Storage;

namespace Pockit.Core.Cores;

/// <summary>The preset files of a core in <c>Presets/{id}/{kind}</c></summary>
internal static class CorePresets
{
    /// <summary>The <c>.json</c> files relative to the kind's folder</summary>
    /// <param name="kind">The subfolder, eg: <c>Input</c> or <c>Interact</c></param>
    public static IReadOnlyList<string> List(PocketPaths paths, string coreId, string kind)
    {
        var folder = Path.Combine(paths.CorePresets(coreId), kind);
        if (!Directory.Exists(folder))
        {
            return [];
        }

        return Directory.EnumerateFiles(folder, "*.json", SearchOption.AllDirectories)
            .Select(file => Path.GetRelativePath(folder, file).Replace('\\', '/'))
            .Where(file => !file.Split('/').Any(part => part.StartsWith('.')))
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }
}

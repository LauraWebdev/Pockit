using Pockit.Core.Storage;

namespace Pockit.Core.Cores;

public static class CoreUninstaller
{
    /// <summary>Deletes <c>Cores/{id}</c>, <c>Presets/{id}</c> and <c>Settings/{id}</c></summary>
    /// <exception cref="IOException">A file is in use or the card can't be written</exception>
    /// <exception cref="UnauthorizedAccessException">The card can't be written</exception>
    public static Task UninstallAsync(PocketPaths paths, string coreId, CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            foreach (var folder in new[] { paths.Core(coreId), paths.CorePresets(coreId), paths.CoreSettings(coreId) })
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (Directory.Exists(folder))
                {
                    Directory.Delete(folder, recursive: true);
                }
            }
        }, cancellationToken);
    }
}

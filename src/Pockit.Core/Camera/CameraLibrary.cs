using Pockit.Core.Saves;
using Pockit.Core.Screenshots;
using Pockit.Core.Storage;

namespace Pockit.Core.Camera;

public sealed record CameraRoll(SaveFile Save, IReadOnlyList<CameraPhoto> Photos);

/// <summary>The Game Boy Camera saves in <c>Saves</c></summary>
public sealed class CameraLibrary(PocketPaths paths)
{
    public const int DisplayScale = 10;

    public PocketPaths Paths { get; } = paths;

    public string FolderPath => Paths.Saves;

    /// <summary>Reads the photos of every save</summary>
    /// <exception cref="IOException">The card can't be read</exception>
    /// <exception cref="UnauthorizedAccessException">The card can't be read</exception>
    public async Task<IReadOnlyList<CameraRoll>> LoadAllAsync(CancellationToken cancellationToken = default)
    {
        var rolls = new List<CameraRoll>();
        foreach (var save in new SaveLibrary(Paths).LoadAll().Where(CameraSave.IsCamera).OrderBy(s => s.RelativePath, StringComparer.OrdinalIgnoreCase))
        {
            var data = await File.ReadAllBytesAsync(save.Path, cancellationToken).ConfigureAwait(false);
            if (data.Length >= CameraSave.Length)
            {
                rolls.Add(new CameraRoll(save, CameraSave.Read(data)));
            }
        }

        return rolls;
    }

    public static (int Width, int Height) ExportSize(ScreenshotExportSize size)
    {
        var scale = size switch
        {
            ScreenshotExportSize.PocketDisplay => DisplayScale,
            ScreenshotExportSize.Double => 2,
            ScreenshotExportSize.Triple => 3,
            ScreenshotExportSize.Quadruple => 4,
            _ => 1,
        };
        return (CameraPhoto.Width * scale, CameraPhoto.Height * scale);
    }

    public static string ExportFileName(SaveFile save, CameraPhoto photo) => $"{ScreenshotLibrary.ExportName(save.Game)}_{photo.Number:00}.png";
}

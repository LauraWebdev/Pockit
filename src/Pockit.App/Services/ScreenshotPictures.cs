using System;
using System.IO;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Pockit.Core.Screenshots;

namespace Pockit.App.Services;

/// <summary>Opens, scales and exports screenshots</summary>
public static class ScreenshotPictures
{
    /// <exception cref="IOException">The file can't be read</exception>
    /// <exception cref="UnauthorizedAccessException">The file can't be read</exception>
    /// <exception cref="InvalidDataException">The file isn't a picture</exception>
    public static Bitmap Open(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            return new Bitmap(stream);
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or InvalidOperationException)
        {
            throw new InvalidDataException($"{Path.GetFileName(path)} isn't a picture Pockit can read.", e);
        }
    }

    /// <summary>Scales with no interpolation</summary>
    public static Bitmap Scale(Bitmap source, int width, int height)
    {
        var target = new RenderTargetBitmap(new PixelSize(width, height));
        using (var context = target.CreateDrawingContext())
        using (context.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.None }))
        {
            context.DrawImage(source, new Rect(source.Size), new Rect(0, 0, width, height));
        }

        return target;
    }

    /// <summary>Opens <paramref name="screenshot"/> at <paramref name="size"/></summary>
    /// <exception cref="IOException">The file can't be read</exception>
    /// <exception cref="UnauthorizedAccessException">The file can't be read</exception>
    /// <exception cref="InvalidDataException">The file isn't a picture</exception>
    public static Bitmap Render(Screenshot screenshot, ScreenshotExportSize size)
    {
        using var source = Open(screenshot.Path);
        var (width, height) = ScreenshotLibrary.ExportSize(screenshot, size);
        return Scale(source, width, height);
    }

    /// <summary>Saves <paramref name="screenshot"/> as a PNG in <paramref name="folder"/></summary>
    /// <returns>The new file</returns>
    /// <exception cref="IOException">A file can't be read or written</exception>
    /// <exception cref="UnauthorizedAccessException">A file can't be read or written</exception>
    /// <exception cref="InvalidDataException">The screenshot isn't a picture</exception>
    public static string Export(Screenshot screenshot, ScreenshotExportSize size, string folder)
    {
        var path = Path.Combine(folder, ScreenshotLibrary.ExportFileName(screenshot));
        using var picture = Render(screenshot, size);
        picture.Save(path, new PngBitmapEncoderOptions());
        return path;
    }
}

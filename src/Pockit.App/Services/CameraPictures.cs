using System.IO;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Pockit.Core.Camera;
using Pockit.Core.Palettes;
using Pockit.Core.Screenshots;

namespace Pockit.App.Services;

/// <summary>Draws and exports Game Boy Camera photos</summary>
public static class CameraPictures
{
    public static WriteableBitmap Render(CameraPhoto photo, PaletteShades shades)
    {
        var bitmap = new WriteableBitmap(new PixelSize(CameraPhoto.Width, CameraPhoto.Height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
        using var buffer = bitmap.Lock();
        var row = new byte[CameraPhoto.Width * 4];
        for (var y = 0; y < CameraPhoto.Height; y++)
        {
            for (var x = 0; x < CameraPhoto.Width; x++)
            {
                var color = shades[photo.Shades[y * CameraPhoto.Width + x]];
                row[x * 4] = color.B;
                row[x * 4 + 1] = color.G;
                row[x * 4 + 2] = color.R;
                row[x * 4 + 3] = 255;
            }

            Marshal.Copy(row, 0, buffer.Address + y * buffer.RowBytes, row.Length);
        }

        return bitmap;
    }

    public static Bitmap Render(CameraPhoto photo, PaletteShades shades, ScreenshotExportSize size)
    {
        using var source = Render(photo, shades);
        var (width, height) = CameraLibrary.ExportSize(size);
        return ScreenshotPictures.Scale(source, width, height);
    }

    /// <exception cref="IOException">The file can't be written</exception>
    /// <exception cref="UnauthorizedAccessException">The file can't be written</exception>
    public static void Export(CameraPhoto photo, PaletteShades shades, ScreenshotExportSize size, string path)
    {
        using var picture = Render(photo, shades, size);
        picture.Save(path, new PngBitmapEncoderOptions());
    }
}

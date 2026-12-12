using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Pockit.Core.Palettes;

namespace Pockit.App.Services;

/// <summary>Draws the sample scene with a palette</summary>
public static class PalettePictures
{
    public static WriteableBitmap Render(GbPalette palette)
    {
        var bitmap = new WriteableBitmap(new PixelSize(PaletteScene.Width, PaletteScene.Height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
        using var buffer = bitmap.Lock();
        var pixels = PaletteScene.Pixels;
        var row = new byte[PaletteScene.Width * 4];
        for (var y = 0; y < PaletteScene.Height; y++)
        {
            for (var x = 0; x < PaletteScene.Width; x++)
            {
                var pixel = pixels[y * PaletteScene.Width + x];
                var color = palette[pixel.Layer][pixel.Shade];
                row[x * 4] = color.B;
                row[x * 4 + 1] = color.G;
                row[x * 4 + 2] = color.R;
                row[x * 4 + 3] = 255;
            }

            System.Runtime.InteropServices.Marshal.Copy(row, 0, buffer.Address + y * buffer.RowBytes, row.Length);
        }

        return bitmap;
    }

    public static Color ToColor(this RgbColor color) => Color.FromRgb(color.R, color.G, color.B);

    public static RgbColor ToRgb(this Color color) => new(color.R, color.G, color.B);
}

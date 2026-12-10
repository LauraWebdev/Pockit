using System;
using System.IO;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Pockit.Core.Images;

namespace Pockit.App.Services;

/// <summary>Turns pictures into platform images</summary>
public static class PlatformPictures
{
    public const int MaxSourceWidth = PocketImage.PlatformWidth * 4;

    /// <summary>Opens a PNG or JPG as greyscale on white</summary>
    /// <exception cref="IOException">The file can't be read</exception>
    /// <exception cref="UnauthorizedAccessException">The file can't be read</exception>
    /// <exception cref="InvalidDataException">The file isn't a picture</exception>
    public static Bitmap OpenGreyscale(string path)
    {
        Bitmap picture;
        try
        {
            using (var stream = File.OpenRead(path))
            {
                picture = new Bitmap(stream);
            }

            // Rescale to MaxSourceWidth if too big
            if (picture.PixelSize.Width > MaxSourceWidth)
            {
                picture.Dispose();
                using var stream = File.OpenRead(path);
                picture = Bitmap.DecodeToWidth(stream, MaxSourceWidth, BitmapInterpolationMode.HighQuality);
            }
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or InvalidOperationException)
        {
            throw new InvalidDataException($"{Path.GetFileName(path)} isn't a picture Pockit can read.", e);
        }

        using (picture)
        {
            return CoreImages.ToBitmap(ToGreyscale(picture));
        }
    }

    /// <summary>Crops <paramref name="source"/> to the platform frame</summary>
    /// <param name="scale">Source pixels to frame pixels</param>
    /// <param name="offset">Where the source's top left corner is in the frame</param>
    public static PocketImage Crop(Bitmap source, double scale, Point offset)
    {
        var size = new PixelSize(PocketImage.PlatformWidth, PocketImage.PlatformHeight);
        using var target = new RenderTargetBitmap(size);
        using (var context = target.CreateDrawingContext())
        {
            context.FillRectangle(Brushes.White, new Rect(size.ToSize(1)));
            var bounds = new Rect(offset, new Size(source.PixelSize.Width * scale, source.PixelSize.Height * scale));
            using (context.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.HighQuality }))
            {
                context.DrawImage(source, new Rect(source.Size), bounds);
            }
        }

        return ToGreyscale(target);
    }

    private static PocketImage ToGreyscale(Bitmap bitmap)
    {
        var size = bitmap.PixelSize;
        using var copy = new WriteableBitmap(size, new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Unpremul);
        var bgra = new byte[size.Width * size.Height * 4];
        using (var buffer = copy.Lock())
        {
            bitmap.CopyPixels(buffer);
            for (var y = 0; y < size.Height; y++)
            {
                Marshal.Copy(buffer.Address + y * buffer.RowBytes, bgra, y * size.Width * 4, size.Width * 4);
            }
        }

        for (var i = 0; i < bgra.Length; i += 4)
        {
            var alpha = bgra[i + 3] / 255.0;
            for (var c = 0; c < 3; c++)
            {
                bgra[i + c] = (byte)Math.Round(bgra[i + c] * alpha + 255 * (1 - alpha));
            }
        }

        return PocketImage.FromBgra32(bgra, size.Width, size.Height);
    }
}

using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Pockit.Core.SaveStates;

namespace Pockit.App.Services;

/// <summary>Turns the picture of a save state into a bitmap</summary>
public static class SaveStatePictures
{
    /// <param name="pixels">The pixels</param>
    public static Bitmap FromPixels(byte[] pixels)
    {
        var bitmap = new WriteableBitmap(new PixelSize(SaveStatePicture.Width, SaveStatePicture.Height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);
        using var buffer = bitmap.Lock();
        var row = SaveStatePicture.Width * 4;
        for (var y = 0; y < SaveStatePicture.Height; y++)
        {
            Marshal.Copy(pixels, y * row, buffer.Address + y * buffer.RowBytes, row);
        }

        return bitmap;
    }
}

using System;
using System.IO;
using Avalonia.Media.Imaging;

namespace Pockit.App.Services;

/// <summary>Opens screenshots</summary>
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
}

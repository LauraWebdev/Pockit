using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Pockit.Core.Api;
using Pockit.Core.Cores;
using Pockit.Core.Images;
using Pockit.Core.Storage;

namespace Pockit.App.Services;

/// <summary>Loads <c>icon.bin</c> and <c>Platforms/_images</c> from a core</summary>
public sealed class CoreImages(CoreCatalogClient? catalog)
{
    private readonly Dictionary<string, Task<Bitmap?>> _cache = new(StringComparer.OrdinalIgnoreCase);

    private readonly HashSet<string> _failed = new(StringComparer.OrdinalIgnoreCase);

    /// <returns>The picture, or <see langword="null"/> when the core has none</returns>
    public Task<Bitmap?> GetAsync(PocketPaths paths, string coreId, bool installed)
    {
        var key = installed ? CardKey(paths, coreId) : "web:" + coreId;
        return Remember(key, () => installed ? LoadIconAsync(paths, coreId) : DownloadAsync(key, coreId));
    }

    /// <summary>The platform banner</summary>
    /// <returns>The banner, or <see langword="null"/> when neither the card nor the library has one</returns>
    public Task<Bitmap?> GetPlatformAsync(PocketPaths paths, string platformId)
    {
        var key = PlatformKey(paths, platformId);
        return Remember(key, () => LoadPlatformAsync(key, paths, platformId));
    }

    public void Forget(PocketPaths paths, string coreId) => _cache.Remove(CardKey(paths, coreId));

    public void ForgetPlatform(PocketPaths paths, string platformId) => _cache.Remove(PlatformKey(paths, platformId));

    private static string CardKey(PocketPaths paths, string coreId) => $"card:{paths.Root}|{coreId}";

    private static string PlatformKey(PocketPaths paths, string platformId) => $"platform:{paths.Root}|{platformId}";

    private Task<Bitmap?> Remember(string key, Func<Task<Bitmap?>> load)
    {
        lock (_cache)
        {
            if (!_cache.TryGetValue(key, out var task) || _failed.Remove(key))
            {
                task = load();
                _cache[key] = task;
            }

            return task;
        }
    }


    private void DownloadFailed(string key, ApiException e)
    {
        if (e.StatusCode != System.Net.HttpStatusCode.NotFound)
        {
            lock (_cache)
            {
                _failed.Add(key);
            }
        }
    }

    /// <summary>Turns a Pocket image into a bitmap</summary>
    public static Bitmap ToBitmap(PocketImage image)
    {
        var bitmap = new WriteableBitmap(new PixelSize(image.Width, image.Height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);
        using var buffer = bitmap.Lock();
        var bgra = image.ToBgra32();
        for (var y = 0; y < image.Height; y++)
        {
            Marshal.Copy(bgra, y * image.Width * 4, buffer.Address + y * buffer.RowBytes, image.Width * 4);
        }

        return bitmap;
    }

    private static async Task<Bitmap?> LoadIconAsync(PocketPaths paths, string coreId)
    {
        try
        {
            var data = await File.ReadAllBytesAsync(Path.Combine(paths.Core(coreId), CoreFiles.IconBin));
            return ToBitmap(PocketImage.Decode(data, PocketImage.IconSize, PocketImage.IconSize));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
        {
            return null; // Many cores have no icon
        }
    }

    private async Task<Bitmap?> LoadPlatformAsync(string key, PocketPaths paths, string platformId)
    {
        try
        {
            var data = await File.ReadAllBytesAsync(paths.PlatformImage(platformId));
            return ToBitmap(PocketImage.Decode(data, PocketImage.PlatformWidth, PocketImage.PlatformHeight));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
        {
        }

        if (catalog is null)
        {
            return null;
        }

        try
        {
            return new Bitmap(new MemoryStream(await catalog.GetPlatformImageAsync(platformId)));
        }
        catch (ApiException e)
        {
            DownloadFailed(key, e);
            return null;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or NotSupportedException)
        {
            return null;
        }
    }

    private async Task<Bitmap?> DownloadAsync(string key, string coreId)
    {
        if (catalog is null)
        {
            return null;
        }

        try
        {
            var png = await catalog.GetAuthorImageAsync(coreId);
            return new Bitmap(new MemoryStream(png));
        }
        catch (ApiException e)
        {
            DownloadFailed(key, e);
            return null;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or NotSupportedException)
        {
            return null;
        }
    }
}

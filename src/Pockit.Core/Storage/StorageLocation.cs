using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Pockit.Core.Storage;

/// <summary>Where the opened storage is located</summary>
public enum StorageKind
{
    Folder,
    SdCard,
    UsbDevice,
}

/// <summary>Finds out whether a path is a folder, an SD card or the Pocket in USB mode</summary>
public static class StorageLocation
{
    public static StorageKind Detect(string rootPath)
    {
        var fullPath = Path.GetFullPath(rootPath);
        if (Path.GetPathRoot(fullPath) != fullPath)
        {
            return StorageKind.Folder;
        }

        var (vendor, product) = OperatingSystem.IsWindows() ? QueryWindowsDevice(fullPath) : (null, null);
        return Classify(isDriveRoot: true, vendor, product);
    }

    public static StorageKind Classify(bool isDriveRoot, string? vendor, string? product)
    {
        if (!isDriveRoot)
        {
            return StorageKind.Folder;
        }

        // For Analogue Pocket, the vendor is "Analogue" and the product is "Pocket"
        var isPocket = string.Equals(vendor?.Trim(), "ANALOGUE", StringComparison.OrdinalIgnoreCase) && product?.Contains("POCKET", StringComparison.OrdinalIgnoreCase) == true;
        return isPocket ? StorageKind.UsbDevice : StorageKind.SdCard;
    }

    /// <summary>Reads the USB vendor/product from a drive</summary>
    /// <returns>Both <see langword="null"/> when the disk can't be defined</returns>
    [SupportedOSPlatform("windows")]
    internal static (string? Vendor, string? Product) QueryWindowsDevice(string driveRoot)
    {
        var volume = @"\\.\" + driveRoot.TrimEnd('\\', '/');
        using var handle = CreateFileW(volume, 0, FileShareRead | FileShareWrite, IntPtr.Zero, OpenExisting, 0, IntPtr.Zero);
        if (handle.IsInvalid)
        {
            return (null, null);
        }

        var query = new StoragePropertyQuery { PropertyId = StorageDeviceProperty, QueryType = PropertyStandardQuery };
        var buffer = new byte[1024];
        if (!DeviceIoControl(handle, IoctlStorageQueryProperty, ref query, Marshal.SizeOf<StoragePropertyQuery>(),
                buffer, buffer.Length, out var returned, IntPtr.Zero) || returned < DescriptorProductIdOffset + 4)
        {
            return (null, null);
        }

        return (ReadDescriptorString(buffer, DescriptorVendorIdOffset), ReadDescriptorString(buffer, DescriptorProductIdOffset));
    }

    /// <summary>Gets STORAGE_DEVICE_DESCRIPTOR from a buffer</summary>
    private static string? ReadDescriptorString(byte[] buffer, int offsetField)
    {
        var offset = BitConverter.ToInt32(buffer, offsetField);
        if (offset <= 0 || offset >= buffer.Length)
        {
            return null;
        }

        var end = Array.IndexOf(buffer, (byte)0, offset);
        var text = Encoding.ASCII.GetString(buffer, offset, (end < 0 ? buffer.Length : end) - offset).Trim();
        return text.Length == 0 ? null : text;
    }
    
    // Data to find an Analogue Pocket in USB mode
    private const uint FileShareRead = 1;
    private const uint FileShareWrite = 2;
    private const uint OpenExisting = 3;
    private const uint IoctlStorageQueryProperty = 0x002D1400;
    private const int StorageDeviceProperty = 0;
    private const int PropertyStandardQuery = 0;
    private const int DescriptorVendorIdOffset = 12;
    private const int DescriptorProductIdOffset = 16;

    [StructLayout(LayoutKind.Sequential)]
    private struct StoragePropertyQuery
    {
        public int PropertyId;
        public int QueryType;
        public int AdditionalParameters;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string fileName, uint desiredAccess, uint shareMode,
        IntPtr securityAttributes, uint creationDisposition, uint flagsAndAttributes, IntPtr templateFile);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool DeviceIoControl(SafeFileHandle device, uint ioControlCode, ref StoragePropertyQuery inBuffer,
        int inBufferSize, byte[] outBuffer, int outBufferSize, out int bytesReturned, IntPtr overlapped);
}

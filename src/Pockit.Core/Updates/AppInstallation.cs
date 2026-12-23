namespace Pockit.Core.Updates;

public enum PackageKind
{
    Unknown,
    WindowsInstaller,
    WindowsPortable,
    AppImage,
    Flatpak,
}

/// <param name="FilePath">The file that starts Pockit</param>
public sealed record AppInstallation(PackageKind Kind, string FilePath)
{
    public bool CanUpdateItself => Kind is PackageKind.WindowsInstaller or PackageKind.WindowsPortable or PackageKind.AppImage;

    public string? AssetSuffix => Kind switch
    {
        PackageKind.WindowsInstaller => "-win-x64-setup.exe",
        PackageKind.WindowsPortable => "-win-x64-portable.zip",
        PackageKind.AppImage => "-linux-x86_64.AppImage",
        PackageKind.Flatpak => "-linux-x86_64.flatpak",
        _ => null,
    };

    public static AppInstallation Detect() =>
        Detect(Environment.ProcessPath ?? string.Empty, OperatingSystem.IsWindows(), Environment.GetEnvironmentVariable);

    internal static AppInstallation Detect(string processPath, bool isWindows, Func<string, string?> environment)
    {
        var folder = Path.GetDirectoryName(processPath) ?? string.Empty;
        if (isWindows)
        {
            if (File.Exists(Path.Combine(folder, "unins000.exe")))
            {
                return new AppInstallation(PackageKind.WindowsInstaller, processPath);
            }

            var isPortable = File.Exists(processPath) && !File.Exists(Path.Combine(folder, "Pockit.App.dll"));
            return new AppInstallation(isPortable ? PackageKind.WindowsPortable : PackageKind.Unknown, processPath);
        }

        if (!string.IsNullOrEmpty(environment("FLATPAK_ID")))
        {
            return new AppInstallation(PackageKind.Flatpak, processPath);
        }

        if (environment("APPIMAGE") is { Length: > 0 } appImage && environment("APPDIR") is { Length: > 0 } mount
            && processPath.StartsWith(mount.TrimEnd('/') + '/', StringComparison.Ordinal))
        {
            return new AppInstallation(PackageKind.AppImage, appImage);
        }

        return new AppInstallation(PackageKind.Unknown, processPath);
    }
}

using Pockit.Core.Updates;

namespace Pockit.Core.Tests.Updates;

public sealed class AppInstallationTests : IDisposable
{
    private readonly TempDirectory _temp = new();

    public void Dispose() => _temp.Dispose();

    private AppInstallation DetectWindows(params string[] files)
    {
        foreach (var file in files)
        {
            File.WriteAllText(Path.Combine(_temp.Path, file), string.Empty);
        }

        return AppInstallation.Detect(Path.Combine(_temp.Path, "Pockit.App.exe"), true, _ => null);
    }

    private static AppInstallation DetectLinux(string processPath, params (string Name, string Value)[] environment) =>
        AppInstallation.Detect(processPath, false, name => environment.FirstOrDefault(e => e.Name == name).Value);

    [Fact]
    public void Uninstaller_MeansInstalled() =>
        Assert.Equal(PackageKind.WindowsInstaller, DetectWindows("Pockit.App.exe", "Pockit.App.dll", "unins000.exe").Kind);

    [Fact]
    public void SingleFile_MeansPortable() => Assert.Equal(PackageKind.WindowsPortable, DetectWindows("Pockit.App.exe").Kind);

    [Fact]
    public void DevelopmentBuild_IsUnknown()
    {
        var installation = DetectWindows("Pockit.App.exe", "Pockit.App.dll");

        Assert.Equal(PackageKind.Unknown, installation.Kind);
        Assert.False(installation.CanUpdateItself);
    }

    [Fact]
    public void AppImage_UsesTheFileInsteadOfTheMount()
    {
        var installation = DetectLinux("/tmp/.mount_Pockit/usr/lib/pockit/Pockit.App", ("APPIMAGE", "/home/me/Pockit.AppImage"), ("APPDIR", "/tmp/.mount_Pockit"));

        Assert.Equal(new AppInstallation(PackageKind.AppImage, "/home/me/Pockit.AppImage"), installation);
    }

    [Fact]
    public void VariablesOfAnotherAppImage_AreIgnored()
    {
        var installation = DetectLinux("/home/me/pockit/Pockit.App", ("APPIMAGE", "/home/me/Terminal.AppImage"), ("APPDIR", "/tmp/.mount_Term"));

        Assert.Equal(PackageKind.Unknown, installation.Kind);
    }
}

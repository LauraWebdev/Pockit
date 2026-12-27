using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Pockit.App.Controls;
using Pockit.App.Services;
using Pockit.App.ViewModels;
using Pockit.App.Views;
using Pockit.Core.Storage;

namespace Pockit.App.Tests;

public sealed class PageTransitionTests : IDisposable
{
    public PageTransitionTests() => Motion.Override = false;

    public void Dispose() => Motion.Override = true;

    private static (MainWindow Window, MainViewModel Vm) ShowMain()
    {
        var vm = new MainViewModel(
            new PocketFolderCheck(Path.GetTempPath(), PocketFolderProblem.None, new DeviceInfo(null, null, new FirmwareVersion(2, 5), null)),
            new SettingsViewModel(), new FirmwareViewModel(), new CoresViewModel(), new PlatformsViewModel(), new PalettesViewModel(), new ScreenshotsViewModel(), new CameraViewModel(), new SavesViewModel());
        var window = new MainWindow { DataContext = vm };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, vm);
    }

    private static TransitioningContentControl Host(MainWindow window) => window.GetVisualDescendants().OfType<TransitioningContentControl>().Single(c => c.Name == "PageHost");

    private static PageTransitionKind? KindOf(MainWindow window) => (Host(window).PageTransition as FluentPageTransition)?.Kind;

    private static void Settle()
    {
        var duration = FluentPageTransition.EnterDuration + FluentPageTransition.ExitDuration + TimeSpan.FromMilliseconds(200);
        var clock = Stopwatch.StartNew();
        while (true)
        {
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
            if (clock.Elapsed > duration)
            {
                return;
            }

            Thread.Sleep(16);
        }
    }

    [AvaloniaFact]
    public void Sections_SlideIn_SubPages_DrillInAndOut()
    {
        var (window, vm) = ShowMain();

        vm.Navigate("Settings");
        Assert.Equal(PageTransitionKind.Entrance, KindOf(window));

        vm.OpenSubPage("Detail", new FirmwareViewModel());
        Assert.Equal(PageTransitionKind.DrillIn, KindOf(window));

        vm.GoBackTo(0);
        Assert.Equal(PageTransitionKind.DrillOut, KindOf(window));

        vm.OpenSubPage("Detail", new FirmwareViewModel());
        vm.Navigate("Firmware");
        Assert.Equal(PageTransitionKind.Entrance, KindOf(window));
    }

    [AvaloniaFact]
    public void AfterTheTransition_OnlyTheNewPageIsShownAtFullOpacity()
    {
        var (window, vm) = ShowMain();
        vm.Navigate("Settings");
        Settle();

        vm.Navigate("Firmware");
        Settle();

        var shown = Host(window).GetVisualDescendants().OfType<UserControl>().Where(c => c.IsEffectivelyVisible).ToList();
        var page = Assert.Single(shown);
        Assert.IsType<FirmwareView>(page);
        Assert.All(page.GetSelfAndVisualAncestors().TakeWhile(v => v != window), v => Assert.Equal(1, v.Opacity));
    }

    [AvaloniaFact]
    public void ReducedMotion_ShowsTheNewPageAtOnce()
    {
        Motion.Override = true;
        var (window, vm) = ShowMain();
        vm.Navigate("Settings");
        Dispatcher.UIThread.RunJobs();

        vm.Navigate("Firmware");
        Dispatcher.UIThread.RunJobs();

        var shown = Host(window).GetVisualDescendants().OfType<UserControl>().Where(c => c.IsEffectivelyVisible).ToList();
        Assert.IsType<FirmwareView>(Assert.Single(shown));
        Assert.All(shown[0].GetSelfAndVisualAncestors().TakeWhile(v => v != window), v => Assert.Equal(1, v.Opacity));
    }
}

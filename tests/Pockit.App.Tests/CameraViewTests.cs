using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using FluentAvalonia.UI.Controls;
using Pockit.App.ViewModels;
using Pockit.App.Views;
using Pockit.Core.Storage;
using Pockit.Core.Tests.Camera;
using static Pockit.App.Tests.Headless;

namespace Pockit.App.Tests;

public sealed class CameraViewTests : IDisposable
{
    private readonly CoresTestEnvironment _env = new();

    public void Dispose() => _env.Dispose();

    private void WriteMemory()
    {
        var save = CameraFiles.Save(album: [0, 1, 2]);
        CameraFiles.Mark(save, slot: 1, shade: 1);
        CameraFiles.Mark(save, slot: 2, shade: 2);
        _env.WriteBytes("Memories/Save States/20261228_011137_GB_C54AC95A_Game Boy Camera.sav", save);
    }

    [AvaloniaFact]
    public async Task Page_ShowsThePhotosAndOpensTheViewer()
    {
        WriteMemory();
        var vm = _env.CreateCamera();
        await vm.LoadAsync();
        var window = Show(new CameraView { DataContext = vm }, 1000, 800);
        await SettleAsync();
        Screenshot(window, "camera-list");

        var texts = VisibleTexts(window);
        Assert.Contains("Game Boy Camera", texts);
        Assert.Contains("Photo 3", texts);
        Assert.Contains("Black & white", texts);
        Assert.DoesNotContain("No camera photos on this card yet", texts);

        vm.OpenCommand.Execute(vm.Shown[0]);
        await SettleAsync();
        Screenshot(window, "camera-viewer");

        texts = VisibleTexts(window);
        Assert.Contains("Memories/Save States", texts);
        Assert.DoesNotContain("Photo 3", texts);
    }

    [AvaloniaFact]
    public async Task Empty_SaysHowPhotosGetOnTheCard()
    {
        var vm = _env.CreateCamera();
        await vm.LoadAsync();
        var window = Show(new CameraView { DataContext = vm }, 1000, 800);
        await SettleAsync();
        Screenshot(window, "camera-empty");

        var texts = VisibleTexts(window);
        Assert.Contains("No camera photos on this card yet", texts);
        Assert.DoesNotContain("Palette", texts);
    }

}

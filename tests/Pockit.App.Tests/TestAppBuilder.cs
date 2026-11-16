using Avalonia;
using Avalonia.Headless;
using Pockit.App.Tests;

[assembly: AvaloniaTestApplication(typeof(TestAppBuilder))]

namespace Pockit.App.Tests;

/// <summary>Headless App container for tests</summary>
public static class TestAppBuilder
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UseSkia()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}

using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using Pockit.App.ViewModels;
using Pockit.Core.Api;
using Pockit.Core.GitHub;
using Pockit.Core.Net;
using Pockit.Core.Tests;
using Pockit.Core.Updates;

namespace Pockit.App.Tests;

internal sealed class UpdateTestEnvironment : IDisposable
{
    private static readonly byte[] Zip = TestZip.Create(("Pockit.App.exe", "new app"));

    private readonly TempDirectory _temp = new();

    public UpdateTestEnvironment(PackageKind kind = PackageKind.WindowsPortable)
    {
        AppPath = Path.Combine(_temp.Path, "app", "Pockit.App.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(AppPath)!);
        File.WriteAllText(AppPath, "old app");

        var http = new StubHttpHandler(Respond).CreateClient();
        var installation = new AppInstallation(kind, AppPath);
        var current = new AppVersion(1, 0, 0);
        var gitHub = new GitHubClient(new CachedApiClient(http, new ApiCache(Path.Combine(_temp.Path, "cache")), TimeProvider.System), () => null);
        Updates = new UpdateViewModel(new UpdateServices(new AppUpdateClient(gitHub, installation, current),
            new AppUpdater(new FileDownloader(http), installation, Path.Combine(_temp.Path, "updates")), installation, current, TimeProvider.System,
            uri => { Opened.Add(uri.AbsoluteUri); return Task.CompletedTask; }, Restarts.Add));
    }

    public UpdateViewModel Updates { get; }

    public string AppPath { get; }

    public string LatestTag { get; set; } = "v1.1.0";

    public bool IsOnline { get; set; } = true;

    public bool IsDamaged { get; set; }

    public Action? Downloading { get; set; }

    public List<string> Opened { get; } = [];

    public List<ProcessStartInfo> Restarts { get; } = [];

    public void Dispose() => _temp.Dispose();

    private HttpResponseMessage Respond(HttpRequestMessage request)
    {
        if (!IsOnline)
        {
            return StubHttpHandler.Status(HttpStatusCode.BadGateway);
        }

        if (request.RequestUri!.Host != "api.github.com")
        {
            Downloading?.Invoke();
            return StubHttpHandler.Bytes(IsDamaged ? [1, 2, 3] : Zip);
        }

        var version = LatestTag[1..];
        return StubHttpHandler.Json($$"""
            {"tag_name":"{{LatestTag}}","body":"## New\n- Pockit updates itself\n- Faster lists","html_url":"https://github.com/LauraWebdev/Pockit/releases/tag/{{LatestTag}}","assets":[
              {"name":"Pockit-{{version}}-win-x64-portable.zip","browser_download_url":"https://github.com/dl/p.zip","size":61000000,"digest":"sha256:{{Convert.ToHexStringLower(SHA256.HashData(Zip))}}"},
              {"name":"Pockit-{{version}}-linux-x86_64.flatpak","browser_download_url":"https://github.com/dl/p.flatpak","size":40000000,"digest":"sha256:ab"}]}
            """);
    }
}

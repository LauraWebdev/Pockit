using System.IO.Compression;
using System.Net;
using System.Text;
using Pockit.App.Services;
using Pockit.App.ViewModels;
using Pockit.Core.Api;
using Pockit.Core.Cores;
using Pockit.Core.GitHub;
using Pockit.Core.Net;
using Pockit.Core.Palettes;
using Pockit.Core.Platforms;
using Pockit.Core.Settings;
using Pockit.Core.Storage;
using Pockit.Core.Tests;

namespace Pockit.App.Tests;

/// <summary>Core testing related</summary>
public sealed class CoresTestEnvironment : IDisposable
{
    // agg23.SNES is installed with an update, jotego.jtcps2 and spiritualized.GG aren't installed
    private const string CoresJson = """
        {"data":[
          {"id":"agg23.SNES","repository":{"platform":"github","owner":"agg23","name":"openfpga-snes","funding":{"github":["https://github.com/sponsors/agg23"]}},
           "releases":[
             {"download_url":"https://example.test/snes-0.5.0.zip","requires_license":false,
              "core":{"metadata":{"platform_ids":["snes"],"version":"0.5.0","date_release":"2026-11-01"},"framework":{"version_required":"1.1"}},"data":{"data_slots":[]}},
             {"download_url":"https://example.test/snes-0.4.4.zip","requires_license":false,
              "core":{"metadata":{"platform_ids":["snes"],"version":"0.4.4","date_release":"2024-09-16"},"framework":{"version_required":"1.1"}},"data":{"data_slots":[]}}]},
          {"id":"jotego.jtcps2","repository":{"platform":"github","owner":"jotego","name":"jtcps2"},
           "releases":[{"download_url":"https://example.test/jtcps2.zip","requires_license":true,
              "core":{"metadata":{"platform_ids":["jtcps2"],"version":"0.9.1","date_release":"2025-05-03"},"framework":{"version_required":"1.1"}},
              "data":{"data_slots":[]},"updaters":{"license":{"filename":"jtbeta.zip"}}}]},
          {"id":"spiritualized.GG","repository":{"platform":"github","owner":"spiritualized1997","name":"openFPGA-GG"},
           "releases":[{"download_url":"https://example.test/gg.zip","requires_license":false,
              "core":{"metadata":{"platform_ids":["gg"],"version":"1.2.0","date_release":"2025-02-07"},"framework":{"version_required":"9.0"}},"data":{"data_slots":[]}}]}
        ]}
        """;

    private const string PlatformsJson = """
        {"data":[
          {"id":"snes","name":"Super NES","category":"Console","manufacturer":"Nintendo","year":1990},
          {"id":"jtcps2","name":"CP System II","category":"Arcade","manufacturer":"Capcom","year":1993},
          {"id":"gg","name":"Game Gear","category":"Handheld","manufacturer":"Sega","year":1990}
        ]}
        """;

    // agg23.SNES declares AI use, me.Homebrew has some AI commits, jotego.jtcps2 shows none, spiritualized.GG wasn't checked
    private const string AiReportJson = """
        {
          "agg23.SNES":{"last_run":1797012105339,"results":{
            "DeclarationCheck":[{"name":"Author declares AI use","score":"DeclaredAi","output":["Author declares AI use: Claude"]}],
            "CommitsCheck":[{"name":"Co-author check","score":{"SuspectedAi":0.96153843},"output":["Of the last 26 commit messages 25 mention Claude"]}],
            "ReadmeCheck":[]},"overall_score":1.0},
          "me.Homebrew":{"last_run":1797012105339,"results":{
            "CommitsCheck":[{"name":"Co-author check","score":{"SuspectedAi":0.44},"output":["Of the last 100 commit messages 44 mention Claude"]}]},"overall_score":0.44},
          "jotego.jtcps2":{"last_run":1797012105339,"results":{
            "CommitsCheck":[{"name":"Pre-AI check","score":"GuaranteeHuman","output":[]}],"ReadmeCheck":[]},"overall_score":0.0}
        }
        """;

    private const string PackListJson = """
        [{"owner":"pixelfolk","repository":"Platform-Images","variant":"Japan","image_platforms":["snes"],"data_platforms":["snes"]},
         {"owner":"mono-art","repository":"Retro-Logos","image_platforms":[],"data_platforms":["snes"]}]
        """;

    private readonly TempDirectory _temp = new();

    public CoresTestEnvironment()
    {
        Paths = new PocketPaths(Path.Combine(_temp.Path, "card"));
        Handler = new StubHttpHandler(Respond);

        Write("Cores/agg23.SNES/core.json", CoreJson("agg23", "SNES", "snes", "0.4.4"));
        Write("Cores/agg23.SNES/data.json", """
            {"data":{"data_slots":[{"name":"BIOS","id":1,"required":true,"parameters":0,"filename":"bios.bin"}]}}
            """);
        Write("Cores/agg23.SNES/interact.json", """
            {"interact":{"variables":[
              {"name":"CPU Turbo","id":15,"type":"check","persist":true,"defaultval":0,"value":1},
              {"name":"Controller","id":30,"type":"list","persist":true,"defaultval":0,"options":[{"name":"Gamepad","value":0},{"name":"Mouse","value":1}]}]}}
            """);
        Write("Cores/agg23.SNES/input.json", """
            {"input":{"controllers":[{"type":"default","mappings":[{"id":0,"name":"A Button","key":"pad_btn_a"}]}]}}
            """);
        Write("Cores/agg23.SNES/video.json", """{"video":{"magic":"APF_VER_1","scaler_modes":[],"display_modes":[{"id":"0x10"}]}}""");
        Write("Assets/snes/common/game.sfc");
        Write("Cores/me.Homebrew/core.json", CoreJson("me", "Homebrew", "snes", "1.0"));
        Write("Platforms/snes.json", """{"platform":{"category":"Console","name":"Super Nintendo","manufacturer":"Nintendo","year":1990}}""");

        var http = Handler.CreateClient();
        var api = new CachedApiClient(http, new ApiCache(Path.Combine(_temp.Path, "cache")), TimeProvider.System);
        Settings = new SettingsViewModel(new AppSettingsStore(Path.Combine(_temp.Path, "settings.json")), new AppSettings(), _ => { }, _temp.Path,
            _ => Task.CompletedTask);
        var catalog = new CoreCatalogClient(api);
        Services = new CoreServices(catalog, new AiCheckClient(api), new GitHubClient(api, () => null),
            new CoreReleaseInstaller(new FileDownloader(http), Path.Combine(_temp.Path, "downloads")), new CoreImages(catalog), Dialogs,
            uri => { OpenedUris.Add(uri); return Task.CompletedTask; },
            path => { OpenedFolders.Add(path); return Task.CompletedTask; });
        PlatformServices = new PlatformServices(new PlatformPackClient(api, new FileDownloader(http), Path.Combine(_temp.Path, "cache"), TimeProvider.System),
            Services.Images, Dialogs, path => { OpenedFolders.Add(path); return Task.CompletedTask; });
        PaletteServices = new PaletteServices(new PaletteCatalogClient(Services.GitHub, new FileDownloader(http), Path.Combine(_temp.Path, "cache")), Dialogs,
            path => { OpenedFolders.Add(path); return Task.CompletedTask; },
            uri => { OpenedUris.Add(uri); return Task.CompletedTask; },
            text => { Clipboard = text; return Task.CompletedTask; },
            () => Task.FromResult(Clipboard));
    }

    public ScreenshotServices ScreenshotServices => new(Dialogs,
        path => { OpenedFolders.Add(path); return Task.CompletedTask; },
        picture => { CopiedPicture = picture; return Task.CompletedTask; },
        files => { CopiedFiles = files; return Task.CompletedTask; },
        Time);

    public ScreenshotsViewModel CreateScreenshots() => new(Paths, ScreenshotServices);

    public string BackupFolder => Path.Combine(_temp.Path, "save backups");

    public SaveServices SaveServices => new(Dialogs, path => { OpenedFolders.Add(path); return Task.CompletedTask; }, Time, BackupFolder);

    public SavesViewModel CreateSaves() => new(Paths, SaveServices, Settings);

    public void WriteSave(string relativePath, string content, DateTimeOffset changedAt)
    {
        Write("Saves/" + relativePath, content);
        File.SetLastWriteTimeUtc(Paths.Resolve("Saves/" + relativePath), changedAt.UtcDateTime);
    }

    public void WriteSaveState(string relativePath, byte[] content, DateTimeOffset savedAt)
    {
        WriteBytes("Memories/Save States/" + relativePath, content);
        File.SetLastWriteTimeUtc(Paths.Resolve("Memories/Save States/" + relativePath), savedAt.UtcDateTime);
    }

    /// <summary>Fake clock for test</summary>
    public FakeTime Time { get; } = new(new DateTimeOffset(2026, 12, 15, 18, 30, 0, TimeSpan.Zero));

    /// <summary>Writes a PNG with metadata</summary>
    public void WriteScreenshot(string name, int width, int height, DateTimeOffset takenAt, string game = "", string platform = "", string coreId = "")
    {
        using var bitmap = new Avalonia.Media.Imaging.WriteableBitmap(new Avalonia.PixelSize(width, height), new Avalonia.Vector(96, 96),
            Avalonia.Platform.PixelFormat.Bgra8888, Avalonia.Platform.AlphaFormat.Opaque);
        using (var buffer = bitmap.Lock())
        {
            var row = new byte[width * 4];
            for (var y = 0; y < height; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    var shade = (byte)(x % 2 == 0 ? 0x20 : 0xD0);
                    row[x * 4] = shade;
                    row[x * 4 + 1] = shade;
                    row[x * 4 + 2] = shade;
                    row[x * 4 + 3] = 0xFF;
                }

                System.Runtime.InteropServices.Marshal.Copy(row, 0, buffer.Address + y * buffer.RowBytes, row.Length);
            }
        }

        using var stream = new MemoryStream();
        bitmap.Save(stream, new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
        var metadata = new byte[Pockit.Core.Screenshots.ScreenshotMetadata.Length];
        var (author, core) = coreId.Split('.') is [var a, var c] ? (a, c) : (string.Empty, string.Empty);
        Encoding.UTF8.GetBytes(author).CopyTo(metadata, 0);
        Encoding.UTF8.GetBytes(core).CopyTo(metadata, 32);
        Encoding.UTF8.GetBytes(game).CopyTo(metadata, 96);
        Encoding.UTF8.GetBytes(platform).CopyTo(metadata, metadata.Length - 160);

        var path = "Memories/Screenshots/" + name;
        WriteBytes(path, [.. stream.ToArray(), .. metadata]);
        File.SetLastWriteTimeUtc(Paths.Resolve(path), takenAt.UtcDateTime);
    }

    public Avalonia.Media.Imaging.Bitmap? CopiedPicture { get; set; }

    public IReadOnlyList<string>? CopiedFiles { get; set; }

    public const string PaletteZipUrl = "https://example.test/openfpga-palettes.zip";

    public PaletteServices PaletteServices { get; }

    public PalettesViewModel CreatePalettes() => new(Paths, PaletteServices, Settings);

    /// <summary>Fake clipboard for tests</summary>
    public string? Clipboard { get; set; }

    public void WritePalette(string relativePath, GbPalette palette) => WriteBytes("Assets/gb/common/Palettes/" + relativePath, palette.ToBytes());

    public byte[] ReadPalette(string relativePath) => File.ReadAllBytes(Paths.Resolve("Assets/gb/common/Palettes/" + relativePath));

    public bool HasPalette(string relativePath) => File.Exists(Paths.Resolve("Assets/gb/common/Palettes/" + relativePath));

    public static byte[] PaletteZip()
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (path, palette) in new[]
                     {
                         ("Classic/DMG Classic.pal", GbPalette.Classic),
                         ("Classic/Grays.pal", GbPalette.Grays),
                         ("Classic/Mixed.pal", GbPalette.Classic with { Sprites1 = GbPalette.Grays.Background }),
                         ("Pastel/Mint.pal", GbPalette.Same(new PaletteShades(new(0xF0, 0xFF, 0xF4), new(0x9B, 0xE3, 0xC0), new(0x3F, 0x8F, 0x7A), new(0x10, 0x30, 0x2A)), RgbColor.White)),
                     })
            {
                using var entry = zip.CreateEntry("Assets/gb/common/Palettes/" + path).Open();
                entry.Write(palette.ToBytes());
            }
        }

        return stream.ToArray();
    }

    public PlatformServices PlatformServices { get; }

    public PlatformsViewModel CreatePlatforms() => new(Paths, PlatformServices, Settings, CreateCores());

    public PocketPaths Paths { get; }

    public StubHttpHandler Handler { get; }

    public SettingsViewModel Settings { get; }

    public CoreServices Services { get; }

    public FakeDialogs Dialogs { get; } = new();

    public List<Uri> OpenedUris { get; } = [];

    public List<string> OpenedFolders { get; } = [];

    public bool Offline { get; set; }

    public string? AiReport { get; set; }

    public int ExtraLibraryCores { get; set; }

    public void Dispose() => _temp.Dispose();

    public CoresViewModel CreateCores(FirmwareVersion? firmware = null) =>
        new(Paths, new DeviceInfo("Analogue Pocket", null, firmware ?? new FirmwareVersion(2, 5), null), Services, Settings);

    public void Write(string path, string content = "x")
    {
        var full = Paths.Resolve(path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, content);
    }

    public string Read(string path) => File.ReadAllText(Paths.Resolve(path));

    public void WriteBytes(string path, byte[] content)
    {
        var full = Paths.Resolve(path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllBytes(full, content);
    }

    public static byte[] PlatformBanner()
    {
        // Sample image
        var data = new byte[521 * 165 * 2];
        for (var i = 0; i < data.Length; i += 2)
        {
            data[i] = (byte)((i / 2 / 165) % 40 < 20 ? 0x20 : 0xD0);
        }

        return data;
    }

    public static string CoreJson(string author, string name, string platform, string version) => "{\"core\":{\"metadata\":{\"platform_ids\":[\"" + platform + "\"],\"author\":\"" + author + "\",\"shortname\":\"" + name + "\",\"version\":\"" + version + "\",\"description\":\"The " + name + " core\"},\"framework\":{\"version_required\":\"1.1\",\"sleep_supported\":true,\"dock\":{\"supported\":true,\"analog_output\":false},\"hardware\":{\"cartridge_adapter\":-1}}}}";

    public static byte[] Zip(params (string Path, string Content)[] files)
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (path, content) in files)
            {
                using var writer = new StreamWriter(zip.CreateEntry(path).Open());
                writer.Write(content);
            }
        }

        return stream.ToArray();
    }

    /// <summary>Example pack</summary>
    public static byte[] PackZip()
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            using (var writer = new StreamWriter(zip.CreateEntry("pixelfolk__Platform-Images__Japan/Platforms/snes.json").Open()))
            {
                writer.Write("""{"platform":{"category":"Console","name":"Super Famicom","manufacturer":"Nintendo","year":1990}}""");
            }

            using (var entry = zip.CreateEntry("pixelfolk__Platform-Images__Japan/Platforms/_images/snes.bin").Open())
            {
                entry.Write(PlatformBanner());
            }

            using (var writer = new StreamWriter(zip.CreateEntry("mono-art__Retro-Logos__default/Platforms/snes.json").Open()))
            {
                writer.Write("""{"platform":{"category":"Console","name":"Super Nintendo","manufacturer":"Nintendo","year":1990}}""");
            }
        }

        return stream.ToArray();
    }

    private static string WithExtraCores(string json, int count)
    {
        var extra = Enumerable.Range(1, count).Select(i => "{\"id\":\"dev" + i + ".Core" + i + "\",\"repository\":{\"platform\":\"github\",\"owner\":\"dev" + i + "\",\"name\":\"core" + i + "\"},\"releases\":[{\"download_url\":\"https://example.test/core" + i + ".zip\",\"requires_license\":false,\"core\":{\"metadata\":{\"platform_ids\":[\"gg\"],\"version\":\"1.0." + i + "\",\"date_release\":\"2025-01-01\"},\"framework\":{\"version_required\":\"1.1\"}},\"data\":{\"data_slots\":[]}}]}");
        var end = json.LastIndexOf(']');
        return json[..end] + "," + string.Join(",", extra) + json[end..];
    }

    private HttpResponseMessage Respond(HttpRequestMessage request)
    {
        if (Offline)
        {
            throw new HttpRequestException("offline");
        }

        var url = request.RequestUri!.AbsoluteUri;
        return url switch
        {
            PlatformPackClient.DefaultSource + "/image_packs.json" => StubHttpHandler.Json(PackListJson),
            PlatformPackClient.DefaultSource + "/platforms.zip" => StubHttpHandler.Bytes(PackZip()),
            CoreCatalogClient.CoresUrl => StubHttpHandler.Json(ExtraLibraryCores == 0 ? CoresJson : WithExtraCores(CoresJson, ExtraLibraryCores)),
            CoreCatalogClient.PlatformsUrl => StubHttpHandler.Json(PlatformsJson),
            "https://api.github.com/repos/davewongillies/openfpga-palettes/releases/latest" => StubHttpHandler.Json(
                $$"""{"tag_name":"2026-03-13","published_at":"2026-03-13T10:00:00Z","assets":[{"name":"palettes.zip","browser_download_url":"{{PaletteZipUrl}}","download_count":1}]}"""),
            PaletteZipUrl => StubHttpHandler.Bytes(PaletteZip()),
            AiCheckClient.ReportUrl => StubHttpHandler.Json(AiReport ?? AiReportJson),
            "https://example.test/snes-0.5.0.zip" => StubHttpHandler.Bytes(Zip(("Cores/agg23.SNES/core.json", CoreJson("agg23", "SNES", "snes", "0.5.0")))),
            "https://example.test/gg.zip" => StubHttpHandler.Bytes(Zip(("Cores/spiritualized.GG/core.json", CoreJson("spiritualized", "GG", "gg", "1.2.0")))),
            "https://api.github.com/repos/jotego/jtcps2/readme" => StubHttpHandler.Json(
                $$"""{"content":"{{Convert.ToBase64String(Encoding.UTF8.GetBytes("# CP System II\n\nVerilog core of the Capcom CP System II."))}}","encoding":"base64","html_url":"https://github.com/jotego/jtcps2#readme"}"""),
            "https://api.github.com/repos/agg23/openfpga-snes/readme" => StubHttpHandler.Json(
                $$"""{"content":"{{Convert.ToBase64String(Encoding.UTF8.GetBytes("# SNES for Analogue Pocket\n\nPlace your ROMs in Assets/snes/common."))}}","encoding":"base64","html_url":"https://github.com/agg23/openfpga-snes#readme"}"""),
            "https://api.github.com/repos/agg23/openfpga-snes/releases?per_page=100" => StubHttpHandler.Json("""
                [{"tag_name":"0.5.0","published_at":"2026-11-01T00:00:00Z","body":"- Fix: Mode 7","assets":[{"browser_download_url":"https://example.test/snes-0.5.0.zip","download_count":1200}]},
                 {"tag_name":"0.4.4","published_at":"2024-09-16T00:00:00Z","body":"- Older","assets":[{"browser_download_url":"https://example.test/snes-0.4.4.zip","download_count":34}]}]
                """),
            _ => StubHttpHandler.Status(HttpStatusCode.NotFound),
        };
    }
}


public sealed class FakeTime(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;

    public override DateTimeOffset GetUtcNow() => Now;

    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
}

public sealed class FakeDialogs : ICoreDialogs, IPlatformDialogs, IPaletteDialogs, IScreenshotDialogs, ISaveDialogs
{
    public string? SaveFolder { get; set; }

    public string? SaveFile { get; set; }

    public IReadOnlyList<string> SaveStates { get; set; } = [];

    public List<string> Messages { get; } = [];

    public Task<string?> PickSaveFolderAsync(string title) => Task.FromResult(SaveFolder);

    public Task<string?> PickSaveFileAsync(string title) => Task.FromResult(SaveFile);

    public Task<IReadOnlyList<string>> PickSaveStatesAsync() => Task.FromResult(SaveStates);

    public string? ExportFolder { get; set; }

    public Task<string?> PickExportFolderAsync() => Task.FromResult(ExportFolder);

    public Func<PaletteFormViewModel, bool>? OnForm { get; set; }

    public List<PaletteFormViewModel> Forms { get; } = [];

    public Task<bool> ShowFormAsync(PaletteFormViewModel form)
    {
        Forms.Add(form);
        return Task.FromResult(OnForm?.Invoke(form) ?? false);
    }

    public string? PictureToPick { get; set; }

    public Func<ImageCropViewModel, bool>? OnCrop { get; set; }

    public Func<PackImagePickerViewModel, Task<bool>>? OnImagePicker { get; set; }

    public Func<PackDataPickerViewModel, Task<bool>>? OnDataPicker { get; set; }

    public Task<string?> PickPictureAsync() => Task.FromResult(PictureToPick);

    public Task<bool> CropAsync(ImageCropViewModel crop) => Task.FromResult(OnCrop?.Invoke(crop) ?? false);

    public Task<bool> ChooseImageAsync(PackImagePickerViewModel picker) => OnImagePicker?.Invoke(picker) ?? Task.FromResult(false);

    public Task<bool> ChooseDataAsync(PackDataPickerViewModel picker) => OnDataPicker?.Invoke(picker) ?? Task.FromResult(false);

    public string? ZipToPick { get; set; }

    public bool Answer { get; set; } = true;

    public Action<InstallPackageViewModel>? OnPackage { get; set; }

    public List<string> Asked { get; } = [];

    public Task<string?> PickZipAsync() => Task.FromResult(ZipToPick);

    public Task<bool> ConfirmPackageAsync(InstallPackageViewModel package)
    {
        Asked.Add(package.Title);
        OnPackage?.Invoke(package);
        return Task.FromResult(Answer);
    }

    public Task<bool> ConfirmAsync(string title, string message, string action)
    {
        Asked.Add(title);
        Messages.Add(message);
        return Task.FromResult(Answer);
    }
}

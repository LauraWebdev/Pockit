using System.IO.Compression;
using Pockit.Core.Cores;
using Pockit.Core.Storage;

namespace Pockit.Core.Tests.Cores;

public sealed class CoreInstallerTests : IDisposable
{
    private readonly TempDirectory _temp = new();
    private readonly PocketPaths _paths;

    public CoreInstallerTests() => _paths = new PocketPaths(_temp.Path);

    public void Dispose() => _temp.Dispose();

    private void Write(string path, string content = "old")
    {
        var full = _paths.Resolve(path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, content);
    }

    private string Read(string path) => File.ReadAllText(_paths.Resolve(path));

    private static MemoryStream Zip(params (string Path, string Content)[] files)
    {
        var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (path, content) in files)
            {
                using var writer = new StreamWriter(zip.CreateEntry(path).Open());
                writer.Write(content);
            }
        }

        stream.Position = 0;
        return stream;
    }

    private static string CoreJson(string author, string name, string platform) => "{\"core\":{\"metadata\":{\"platform_ids\":[\"" + platform + "\"],\"author\":\"" + author + "\",\"shortname\":\"" + name + "\",\"version\":\"2.0\"}}}";

    [Fact]
    public void Open_RemovesAWrapperFolderAndMarksJunk()
    {
        using var package = CorePackage.Open(Zip(
            ("core-2.0/Cores/me.Core/core.json", "{}"),
            ("core-2.0/Platforms/snes.json", "{}"),
            ("core-2.0/README.md", "readme"),
            ("__MACOSX/core-2.0/._core.json", "")), _paths);

        Assert.Equal(["Cores/me.Core/core.json", "Platforms/snes.json", "README.md", "__MACOSX/core-2.0/._core.json"], package.Files.Select(f => f.Path));
        Assert.Equal(["Cores/me.Core/core.json", "Platforms/snes.json"], package.Files.Where(f => f.SelectedByDefault).Select(f => f.Path));
        Assert.Equal(["me.Core"], package.CoreIds);
    }

    [Fact]
    public void Open_KeepsExistingAndArchivedPlatformsByDefault()
    {
        Write("Platforms/snes.json");
        Write("Platforms/_archive/gb.json");

        using var package = CorePackage.Open(Zip(("Platforms/snes.json", "new"), ("Platforms/gb.json", "new"), ("Platforms/nes.json", "new")), _paths);

        var files = package.Files.ToDictionary(f => f.Path);
        Assert.False(files["Platforms/snes.json"].SelectedByDefault);
        Assert.False(files["Platforms/gb.json"].SelectedByDefault);
        Assert.Equal("Platforms/_archive/gb.json", files["Platforms/gb.json"].TargetPath);
        Assert.True(files["Platforms/nes.json"].SelectedByDefault);
    }

    [Fact]
    public void Open_DoesNotSelectFilesOutsideThePocketFolders()
    {
        using var package = CorePackage.Open(Zip(
            ("Cores/me.Core/core.json", "{}"),
            ("GB Studio/game.pocket", "x"),
            ("Saves/gb/common/game.sav", "x"),
            ("System/x.bin", "x"),
            ("Tools/reverse.exe", "x"),
            ("bitstream.rbf_r", "x"),
            ("README.md", "readme")), _paths);

        var files = package.Files.ToDictionary(f => f.Path);
        Assert.Equal(["bitstream.rbf_r", "System/x.bin", "Tools/reverse.exe"], package.Files.Where(f => f.IsOutsidePocketFolders).Select(f => f.Path).Order(StringComparer.OrdinalIgnoreCase));
        Assert.Equal(["Cores/me.Core/core.json", "GB Studio/game.pocket", "Saves/gb/common/game.sav"], package.Files.Where(f => f.SelectedByDefault).Select(f => f.Path));
        Assert.False(files["README.md"].IsOutsidePocketFolders);
    }

    [Fact]
    public void Open_SkipsEntriesThatLeaveTheCard()
    {
        using var package = CorePackage.Open(Zip(("../evil.txt", "x"), ("Cores/me.Core/core.json", "{}")), _paths);

        Assert.Equal(["Cores/me.Core/core.json"], package.Files.Select(f => f.Path));
    }

    [Fact]
    public async Task Install_WritesSelectedFilesAndRemovesMovedCopiesInTheSameFolderOnly()
    {
        Write("Cores/me.Core/old/bitstream.rbf_r");
        Write("Assets/snes/common/sub/bios.bin");
        Write("Assets/snes/other.Core/bios.bin", "other core");
        using var package = CorePackage.Open(Zip(
            ("Cores/me.Core/core.json", CoreJson("me", "Core", "snes")),
            ("Cores/me.Core/bitstream.rbf_r", "new"),
            ("Assets/snes/common/bios.bin", "new"),
            ("Platforms/snes.json", "new")), _paths);

        var progress = new List<InstallProgress>();
        var result = await CoreInstaller.InstallAsync(_paths, package,
            new HashSet<string> { "Cores/me.Core/core.json", "Cores/me.Core/bitstream.rbf_r", "Assets/snes/common/bios.bin" },
            new InstallOptions(), new SyncProgress<InstallProgress>(progress.Add));

        Assert.Equal(["me.Core"], result.InstalledCores);
        Assert.Equal("new", Read("Cores/me.Core/bitstream.rbf_r"));
        Assert.False(File.Exists(_paths.Resolve("Cores/me.Core/old/bitstream.rbf_r")));
        Assert.False(File.Exists(_paths.Resolve("Assets/snes/common/sub/bios.bin")));
        Assert.Equal("other core", Read("Assets/snes/other.Core/bios.bin"));
        Assert.False(File.Exists(_paths.Resolve("Platforms/snes.json")));
        Assert.Equal(new InstallProgress(0, 3, 0, progress[0].BytesTotal), progress[0]);
        Assert.True(progress[0].BytesTotal > 6);
        Assert.Equal(new InstallProgress(3, 3, progress[0].BytesTotal, progress[0].BytesTotal), progress[^1]);
        Assert.Equal(progress.OrderBy(p => p.BytesDone).ThenBy(p => p.FilesDone), progress);
    }

    [Fact]
    public async Task Install_FindsAndMigratesReplacedCores()
    {
        Write("Cores/old.Core/core.json", CoreJson("old", "Core", "snes"));
        Write("Assets/snes/old.Core/game.rom", "rom");
        Write("Saves/snes/old.Core/game.sav", "old save");
        Write("Saves/snes/new.Core/game.sav", "new save");
        Write("Settings/old.Core/Interact/_core/interact_persist.json", "settings");
        using var package = CorePackage.Open(Zip(
            ("Cores/new.Core/core.json", CoreJson("new", "Core", "snes")),
            ("Cores/new.Core/updaters.json", """{"previous":[{"author":"old","shortname":"Core","platform_id":"snes"},{"author":"gone","shortname":"Core"}]}""")), _paths);

        var result = await CoreInstaller.InstallAsync(_paths, package, package.Files.Select(f => f.Path).ToHashSet(), new InstallOptions());

        var replacement = Assert.Single(result.Replacements);
        Assert.Equal(new CoreReplacement("old.Core", "snes", "new.Core", "snes"), replacement);

        await ReplacedCores.MigrateAsync(_paths, replacement);

        Assert.False(Directory.Exists(_paths.Core("old.Core")));
        Assert.Equal("rom", Read("Assets/snes/new.Core/game.rom"));
        Assert.Equal("new save", Read("Saves/snes/new.Core/game.sav"));
        Assert.Equal("old save", Read("Saves/snes/old.Core/game.sav")); // Never overwritten, so it stays
        Assert.Equal("settings", Read("Settings/new.Core/Interact/_core/interact_persist.json"));
        Assert.False(Directory.Exists(_paths.Resolve("Assets/snes/old.Core")));
    }

    private sealed class SyncProgress<T>(Action<T> report) : IProgress<T>
    {
        public void Report(T value) => report(value);
    }
}

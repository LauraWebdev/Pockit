using Pockit.Core.Saves;
using Pockit.Core.Storage;

namespace Pockit.Core.Tests.Saves;

public sealed class SaveBackupStoreTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 13, 58, 0, TimeSpan.Zero);
    private static readonly DateTime Played = new(2026, 12, 14, 21, 30, 0, DateTimeKind.Utc);

    private readonly TempDirectory _temp = new();
    private readonly SaveLibrary _library;
    private readonly SaveBackupStore _store;
    private readonly string _savePath;

    public SaveBackupStoreTests()
    {
        _library = new SaveLibrary(new PocketPaths(Path.Combine(_temp.Path, "card")));
        _store = new SaveBackupStore(Path.Combine(_temp.Path, "backups"));
        _savePath = Path.Combine(_library.FolderPath, "gba", "common", "Metroid Fusion.sav");
        Directory.CreateDirectory(Path.GetDirectoryName(_savePath)!);
        Play("sector 1", Played);
    }

    public void Dispose() => _temp.Dispose();

    private SaveFile Save => Assert.Single(_library.LoadAll());

    private void Play(string content, DateTime changed)
    {
        File.WriteAllText(_savePath, content);
        File.SetLastWriteTimeUtc(_savePath, changed);
    }

    [Fact]
    public async Task BackUp_StoresAVersionNamedByTheTime()
    {
        var (version, isNew) = await _store.BackUpAsync(Save, Now);

        Assert.True(isNew);
        Assert.Equal(Path.Combine(_store.Folder, "gba", "common", "Metroid Fusion.sav", "20261215T135800Z.sav"), version.Path);
        Assert.Equal("sector 1", File.ReadAllText(version.Path));
        Assert.Equal(Now, version.BackedUpAt);
        Assert.Equal(Played, version.ChangedAt.UtcDateTime);

        var stored = Assert.Single(_store.Versions(Save));
        Assert.Equal(version, stored);
    }

    [Fact]
    public async Task BackUp_LeavesNoVersionWhenTheCopyFails()
    {
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _store.BackUpAsync(Save, Now, new CancellationToken(true)));

        Assert.Empty(_store.Versions(Save));
        Assert.Empty(Directory.GetFiles(_store.FolderOf(Save)));
    }

    [Fact]
    public async Task BackUp_KeepsOneVersionPerContent()
    {
        var (first, _) = await _store.BackUpAsync(Save, Now);

        var (again, isNew) = await _store.BackUpAsync(Save, Now.AddHours(1));
        Assert.False(isNew);
        Assert.Equal(first, again);

        Play("sector 2", Played.AddDays(1));
        var (second, _) = await _store.BackUpAsync(Save, Now.AddDays(1));

        Assert.Equal([second, first], _store.Versions(Save));
    }

    [Fact]
    public async Task FindCurrent_IsTheVersionWithTheSameContent()
    {
        var (first, _) = await _store.BackUpAsync(Save, Now);
        Assert.Equal(first, await SaveBackupStore.FindCurrentAsync(Save, _store.Versions(Save)));

        // Same size, other content
        Play("sector 9", Played.AddDays(1));
        Assert.Null(await SaveBackupStore.FindCurrentAsync(Save, _store.Versions(Save)));

        Play("sector 1", Played.AddDays(2));
        Assert.Equal(first, await SaveBackupStore.FindCurrentAsync(Save, _store.Versions(Save)));
    }

    [Fact]
    public async Task Status_TellsWhetherTheSaveIsBackedUp()
    {
        Assert.False((await _store.StatusAsync(Save)).IsBackedUp);

        var (first, _) = await _store.BackUpAsync(Save, Now);
        var status = await _store.StatusAsync(Save);
        Assert.True(status.IsBackedUp);
        Assert.Equal([first], status.Versions);

        Play("sector 2", Played.AddDays(1));
        status = await _store.StatusAsync(Save);
        Assert.False(status.IsBackedUp);
        Assert.Single(status.Versions);
    }

    [Fact]
    public async Task Versions_IgnoreOtherFiles()
    {
        await _store.BackUpAsync(Save, Now);
        File.WriteAllText(Path.Combine(_store.FolderOf(Save), "notes.txt"), "mine");

        Assert.Single(_store.Versions(Save));
    }

    [Fact]
    public void Versions_AreEmptyWithoutABackup()
    {
        Assert.Empty(_store.Versions(Save));
    }

    [Fact]
    public async Task Restore_PutsTheVersionBackAndKeepsTheCurrentSave()
    {
        var (first, _) = await _store.BackUpAsync(Save, Now);
        Play("sector 2", Played.AddDays(1));

        var restored = await _store.RestoreAsync(_library, Save, first, Now.AddDays(2));

        Assert.Equal("sector 1", File.ReadAllText(_savePath));
        var versions = _store.Versions(restored);
        Assert.Equal(2, versions.Count);
        Assert.Equal("sector 2", File.ReadAllText(versions[0].Path));
        Assert.Equal(first, await SaveBackupStore.FindCurrentAsync(restored, versions));
    }

    [Fact]
    public async Task Export_NamesTheFileByGameAndTime()
    {
        var (version, _) = await _store.BackUpAsync(Save, Now);
        var folder = Directory.CreateDirectory(Path.Combine(_temp.Path, "export")).FullName;

        var exported = SaveBackupStore.Export(Save, version, folder, TimeZoneInfo.Utc);

        Assert.Equal("Metroid Fusion (20261214_213000).sav", Path.GetFileName(exported));
        Assert.Equal("sector 1", File.ReadAllText(exported));
    }

    [Fact]
    public void FolderOf_RefusesPathsThatLeaveTheBackupFolder()
    {
        var save = new SaveFile(_savePath, "../../elsewhere/Metroid Fusion.sav", DateTimeOffset.UtcNow, 4);

        Assert.Throws<ArgumentException>(() => _store.FolderOf(save));
    }
}

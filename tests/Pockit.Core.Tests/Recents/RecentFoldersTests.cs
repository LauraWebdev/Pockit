using Pockit.Core.Recents;

namespace Pockit.Core.Tests.Recents;

public class RecentFoldersTests
{
    private static readonly DateTimeOffset Monday = new(2026, 12, 7, 9, 0, 0, TimeSpan.Zero);

    /// <summary>An absolute path on this OS</summary>
    private static string Dir(string name) => Path.Combine(Path.GetPathRoot(Path.GetTempPath())!, name);

    [Fact]
    public void Touch_PutsTheNewestFirst()
    {
        var list = new RecentFolderList();
        list.Touch(Dir("one"), Monday);
        list.Touch(Dir("two"), Monday.AddHours(1));

        Assert.Equal([Dir("two"), Dir("one")], list.Items.Select(i => i.Path));
    }

    [Fact]
    public void Touch_MovesAnExistingEntryUpInsteadOfAddingIt()
    {
        var list = new RecentFolderList();
        list.Touch(Dir("one"), Monday);
        list.Touch(Dir("two"), Monday.AddHours(1));

        list.Touch(Dir("one") + Path.DirectorySeparatorChar, Monday.AddHours(2));

        Assert.Equal(2, list.Items.Count);
        Assert.Equal(Dir("one"), list.Items[0].Path);
        Assert.Equal(Monday.AddHours(2), list.Items[0].LastOpened);
    }

    [Fact]
    public void Touch_KeepsTheSeparatorOfADriveRoot()
    {
        var list = new RecentFolderList();
        var root = Path.GetPathRoot(Path.GetTempPath())!;

        list.Touch(root, Monday);

        Assert.Equal(root, list.Items[0].Path);
    }

    [Fact]
    public void Touch_DropsTheOldestBeyondTheLimit()
    {
        var list = new RecentFolderList();
        for (var i = 0; i <= RecentFolderList.MaxCount; i++)
        {
            list.Touch(Dir($"f{i}"), Monday.AddMinutes(i));
        }

        Assert.Equal(RecentFolderList.MaxCount, list.Items.Count);
        Assert.DoesNotContain(list.Items, item => item.Path == Dir("f0"));
    }

    [Fact]
    public void Remove_TakesTheEntryOff()
    {
        var list = new RecentFolderList();
        list.Touch(Dir("one"), Monday);

        Assert.True(list.Remove(Dir("one")));
        Assert.False(list.Remove(Dir("one")));
        Assert.Empty(list.Items);
    }

    [Fact]
    public void Constructor_SortsAndSkipsDuplicatesAndBlankPaths()
    {
        var list = new RecentFolderList([
            new RecentFolder(Dir("old"), Monday),
            new RecentFolder("", Monday),
            new RecentFolder(Dir("new"), Monday.AddDays(1)),
            new RecentFolder(Dir("new") + Path.DirectorySeparatorChar, Monday.AddDays(-1)),
        ]);

        Assert.Equal([Dir("new"), Dir("old")], list.Items.Select(i => i.Path));
    }

    [Fact]
    public async Task Store_RoundTrips()
    {
        using var temp = new TempDirectory();
        var store = new RecentFolderStore(Path.Combine(temp.Path, "sub", "recent.json"));
        var list = new RecentFolderList();
        list.Touch(temp.Path, Monday);

        await store.SaveAsync(list);
        var loaded = await store.LoadAsync();

        var entry = Assert.Single(loaded.Items);
        Assert.Equal(Path.GetFullPath(temp.Path).TrimEnd(Path.DirectorySeparatorChar), entry.Path);
        Assert.Equal(Monday, entry.LastOpened);
    }

    [Fact]
    public async Task Store_GivesAnEmptyListForAMissingFile()
    {
        using var temp = new TempDirectory();
        var store = new RecentFolderStore(Path.Combine(temp.Path, "none.json"));

        Assert.Empty((await store.LoadAsync()).Items);
    }

    [Fact]
    public async Task Store_GivesAnEmptyListForADamagedFile()
    {
        using var temp = new TempDirectory();
        var path = Path.Combine(temp.Path, "recent.json");
        await File.WriteAllTextAsync(path, "{ nope");

        Assert.Empty((await new RecentFolderStore(path).LoadAsync()).Items);
    }
}

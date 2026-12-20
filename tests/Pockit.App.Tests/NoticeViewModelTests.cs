using Pockit.App.ViewModels;

namespace Pockit.App.Tests;

public sealed class NoticeViewModelTests
{
    private readonly List<string> _opened = [];

    private NoticeViewModel Create() => new(path => { _opened.Add(path); return Task.CompletedTask; });

    [Fact]
    public void Show_OpensWithTheText()
    {
        var notice = Create();

        notice.Show("Exported 1 save", "It's in C:\\Saves.", "C:\\Saves");

        Assert.True(notice.IsOpen);
        Assert.Equal("Exported 1 save", notice.Title);
        Assert.Equal("It's in C:\\Saves.", notice.Message);
        Assert.True(notice.HasFolder);
    }

    [Fact]
    public void Show_WithoutFolder_HidesOpenFolder()
    {
        var notice = Create();

        notice.Show("Copied", "Paste it into any app.");

        Assert.False(notice.HasFolder);
    }

    [Fact]
    public void HasFolder_IsFalse_WhenThePageCantOpenFolders()
    {
        var notice = new NoticeViewModel();

        notice.Show("Exported 1 save", "It's in C:\\Saves.", "C:\\Saves");

        Assert.False(notice.HasFolder);
    }

    [Fact]
    public async Task OpenFolder_OpensTheFolderOfTheNotice()
    {
        var notice = Create();
        notice.Show("Exported 1 save", "It's in C:\\Saves.", "C:\\Saves");

        await notice.OpenFolderCommand.ExecuteAsync(null);

        Assert.Equal(["C:\\Saves"], _opened);
    }

    [Fact]
    public void Close_ClosesIt()
    {
        var notice = Create();
        notice.Show("Copied", "Paste it into any app.");

        notice.Close();

        Assert.False(notice.IsOpen);
    }
}

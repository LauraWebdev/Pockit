using System;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Pockit.App.ViewModels;

public sealed partial class NoticeViewModel(Func<string, Task>? openFolder = null) : ViewModelBase
{
    public static TimeSpan Duration { get; } = TimeSpan.FromSeconds(7);

    private int _shown;

    [ObservableProperty]
    public partial bool IsOpen { get; set; }

    [ObservableProperty]
    public partial string? Title { get; private set; }

    [ObservableProperty]
    public partial string? Message { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFolder))]
    public partial string? Folder { get; private set; }

    public bool HasFolder => Folder is not null && openFolder is not null;

    public void Show(string title, string message, string? folder = null)
    {
        Title = title;
        Message = message;
        Folder = folder;
        IsOpen = true;
        _ = CloseLaterAsync(++_shown);
    }

    public void Close() => IsOpen = false;

    [RelayCommand]
    private async Task OpenFolderAsync()
    {
        if (Folder is { } folder && openFolder is not null)
        {
            await openFolder(folder);
        }
    }

    private async Task CloseLaterAsync(int shown)
    {
        await Task.Delay(Duration);
        if (shown == _shown)
        {
            IsOpen = false;
        }
    }
}

using System;
using System.Globalization;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Pockit.App.ViewModels;

/// <summary>The warning that a list is from the cache</summary>
/// <param name="source">What couln't be reached</param>
/// <param name="checkAgain">Loads the list again</param>
public sealed partial class StaleListViewModel(string source, Func<Task> checkAgain) : ViewModelBase
{
    [ObservableProperty]
    public partial bool IsOpen { get; set; }

    [ObservableProperty]
    public partial string? Title { get; private set; }

    public string Message => $"Pockit couldn't reach {source}. Newer entries may be missing.";

    public void Update(bool isStale, DateTimeOffset fetchedAt)
    {
        Title = isStale ? $"Showing the list from {fetchedAt.ToLocalTime().ToString("g", CultureInfo.CurrentCulture)}" : null;
        IsOpen = isStale;
    }

    public void Close() => IsOpen = false;

    [RelayCommand]
    private Task CheckAgainAsync() => checkAgain();
}

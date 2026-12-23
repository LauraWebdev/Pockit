using CommunityToolkit.Mvvm.ComponentModel;

namespace Pockit.App.ViewModels;

/// <summary>A page with an error bar and a notice bar</summary>
/// <param name="root">The card</param>
/// <param name="notice">Pages opened from a list share the notice of the list</param>
public abstract partial class PageViewModel(string root, NoticeViewModel notice) : ViewModelBase
{
    protected const string ReadErrorTitle = "Can't read the card";
    protected const string CardErrorTitle = "Can't write to the card";

    protected string Root { get; } = root;

    [ObservableProperty]
    public partial bool IsErrorOpen { get; set; }

    [ObservableProperty]
    public partial string? ErrorTitle { get; private set; }

    [ObservableProperty]
    public partial string? ErrorMessage { get; private set; }

    public NoticeViewModel Notice { get; } = notice;

    protected virtual string CardErrorMessage => $"Pockit couldn't change files on {Root}. Check that the card is inserted and isn't write-protected.";

    internal void ShowError(string title, string message)
    {
        ErrorTitle = title;
        ErrorMessage = message;
        IsErrorOpen = true;
    }

    internal void ShowCardError() => ShowError(CardErrorTitle, CardErrorMessage);

    protected virtual void OnErrorClosed()
    {
    }

    partial void OnIsErrorOpenChanged(bool value)
    {
        if (!value)
        {
            OnErrorClosed();
        }
    }
}

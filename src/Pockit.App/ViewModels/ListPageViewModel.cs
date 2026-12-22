using System;
using System.IO;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Pockit.App.ViewModels;

/// <summary>A page with a list of what's on the card</summary>
/// <param name="root">The card, for the error message</param>
/// <param name="notice">The notice bar of the page</param>
public abstract partial class ListPageViewModel(string root, NoticeViewModel notice) : PageViewModel(root, notice)
{
    private Task? _firstLoad;
    private bool _reloadPending;

    [ObservableProperty]
    public partial bool IsLoading { get; private set; }

    /// <summary>There is nothing on the card, for the empty state</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasItems))]
    public partial bool IsEmpty { get; private set; }

    public bool HasItems => !IsEmpty;

    [ObservableProperty]
    public partial bool IsSearchEmpty { get; private set; }

    protected abstract int ItemCount { get; }

    protected abstract string FolderPath { get; }

    protected virtual string ReadErrorMessage => $"Pockit couldn't read {FolderPath}. Check that the card is inserted.";

    public Task EnsureLoadedAsync() => _firstLoad ??= LoadAsync();

    [RelayCommand]
    public async Task LoadAsync()
    {
        if (IsLoading)
        {
            _reloadPending = true;
            return;
        }

        IsLoading = true;
        try
        {
            await ReadPageAsync();
            Rebuild();
        }
        finally
        {
            IsLoading = false;
        }

        if (_reloadPending)
        {
            _reloadPending = false;
            await LoadAsync();
        }
    }

    /// <exception cref="IOException">The card can't be read</exception>
    /// <exception cref="UnauthorizedAccessException">The card can't be read</exception>
    protected abstract Task ReadAsync();

    protected abstract void Clear();

    protected abstract void Rebuild();

    protected virtual Task ReadPageAsync() => ReadCardAsync();

    protected async Task ReadCardAsync()
    {
        try
        {
            await ReadAsync();
            if (ErrorTitle == ReadErrorTitle)
            {
                IsErrorOpen = false;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Clear();
            ShowError(ReadErrorTitle, ReadErrorMessage);
        }
    }

    protected void ReloadIfLoaded()
    {
        if (_firstLoad is not null)
        {
            _firstLoad = LoadAsync();
        }
    }

    protected void SkipLoading() => _firstLoad = Task.CompletedTask;

    /// <param name="shown">The number of items after the search and filters</param>
    protected void UpdateEmpty(int shown)
    {
        IsSearchEmpty = shown == 0 && ItemCount > 0;
        UpdateEmpty();
    }

    protected virtual void OnLoadingChanged()
    {
    }

    protected virtual void OnEmptyChanged()
    {
    }

    partial void OnIsLoadingChanged(bool value)
    {
        UpdateEmpty();
        OnLoadingChanged();
    }

    partial void OnIsEmptyChanged(bool value) => OnEmptyChanged();

    private void UpdateEmpty() => IsEmpty = ItemCount == 0 && !IsLoading;
}

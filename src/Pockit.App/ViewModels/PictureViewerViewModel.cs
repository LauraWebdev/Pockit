using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Pockit.App.ViewModels;

public sealed record ScreenshotZoom(string Name, int Scale)
{
    private static readonly ScreenshotZoom[] All =
    [
        new("Fit", 0),
        new("100%", 1),
        new("200%", 2),
        new("300%", 3),
        new("400%", 4),
    ];

    public static IReadOnlyList<ScreenshotZoom> Steps => All;

    public int Step => Array.IndexOf(All, this);

    public override string ToString() => Name;
}

public interface IPictureViewer
{
    object Current { get; }

    IRelayCommand PreviousCommand { get; }

    IRelayCommand NextCommand { get; }

    IAsyncRelayCommand CopyCommand { get; }

    IAsyncRelayCommand DeleteCommand { get; }

    IRelayCommand ToggleDetailsCommand { get; }
}

public abstract partial class PictureViewerViewModel<T> : ViewModelBase, IPictureViewer where T : class
{
    private T _current;

    /// <param name="items">The pictures in the order of the list</param>
    protected PictureViewerViewModel(IEnumerable<T> items, T current)
    {
        Items = new ObservableCollection<T>(items);
        _current = current;
    }

    public ObservableCollection<T> Items { get; }

    public T Current
    {
        get => _current;
        set
        {
            if (SetProperty(ref _current, value))
            {
                OnPropertyChanged(nameof(Selected));
                OnPropertyChanged(nameof(ImageWidth));
                OnPropertyChanged(nameof(ImageHeight));
                CurrentChanged();
            }
        }
    }

    object IPictureViewer.Current => Current;

    public T? Selected
    {
        get => Current;
        set
        {
            if (value is not null)
            {
                Current = value;
            }
        }
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFit), nameof(IsZoomed), nameof(ImageWidth), nameof(ImageHeight))]
    [NotifyCanExecuteChangedFor(nameof(ZoomInCommand), nameof(ZoomOutCommand))]
    public partial ScreenshotZoom Zoom { get; set; } = ScreenshotZoom.Steps[0];

    public bool IsFit => Zoom.Scale == 0;

    public bool IsZoomed => !IsFit;

    [ObservableProperty]
    public partial bool IsDetailsOpen { get; set; } = true;

    public bool HasMany => Items.Count > 1;

    public abstract double ImageWidth { get; }

    public abstract double ImageHeight { get; }

    protected abstract void CurrentChanged();

    protected abstract Task CopyCurrentAsync();

    protected virtual Task DeleteCurrentAsync() => Task.CompletedTask;

    [RelayCommand]
    private void Previous() => Step(-1);

    [RelayCommand]
    private void Next() => Step(1);

    [RelayCommand(CanExecute = nameof(CanZoomIn))]
    private void ZoomIn() => Zoom = ScreenshotZoom.Steps[Zoom.Step + 1];

    [RelayCommand(CanExecute = nameof(CanZoomOut))]
    private void ZoomOut() => Zoom = ScreenshotZoom.Steps[Zoom.Step - 1];

    [RelayCommand]
    private void ToggleDetails() => IsDetailsOpen = !IsDetailsOpen;

    [RelayCommand]
    private Task CopyAsync() => CopyCurrentAsync();

    [RelayCommand]
    private Task DeleteAsync() => DeleteCurrentAsync();

    private bool CanZoomIn() => Zoom.Step < ScreenshotZoom.Steps.Count - 1;

    private bool CanZoomOut() => Zoom.Step > 0;

    private void Step(int by)
    {
        if (Items.Count > 0)
        {
            // Infinite wrap
            Current = Items[((Items.IndexOf(Current) + by) % Items.Count + Items.Count) % Items.Count];
        }
    }
}

using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Pockit.App.ViewModels;

public interface ISelectable
{
    bool IsSelected { get; set; }
}

public abstract class SelectionGroupViewModel<T>(IReadOnlyList<T> items) : ViewModelBase where T : ISelectable
{
    public IReadOnlyList<T> Items { get; } = items;

    /// <summary><see langword="null"/> when some are selected</summary>
    public bool? IsChecked
    {
        get => Items.All(i => i.IsSelected) ? true : Items.Any(i => i.IsSelected) ? null : false;
        set
        {
            // Partly selected groups get selected in full
            var select = Items.Any(i => !i.IsSelected);
            foreach (var item in Items)
            {
                item.IsSelected = select;
            }

            OnPropertyChanged();
        }
    }

    public void Refresh() => OnPropertyChanged(nameof(IsChecked));
}

public interface ISelectionPage : INotifyPropertyChanged
{
    string SelectionText { get; }

    IRelayCommand SelectAllCommand { get; }

    IRelayCommand ClearSelectionCommand { get; }
}

/// <summary>A list where several items can be selected</summary>
/// <param name="root">The card</param>
/// <param name="notice">The notice bar</param>
public abstract partial class SelectionPageViewModel<T>(string root, NoticeViewModel notice) : ListPageViewModel(root, notice), ISelectionPage
    where T : class, ISelectable
{
    private List<T> _items = [];
    private bool _isSelecting;

    public IReadOnlyList<T> All => _items;

    public IReadOnlyList<T> Shown { get; private set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSelecting), nameof(ShowsFilters), nameof(SelectionText))]
    public partial int SelectedCount { get; private set; }

    public bool IsSelecting => SelectedCount > 0;

    public bool ShowsFilters => HasItems && !IsSelecting;

    public string SelectionText => string.Create(CultureInfo.CurrentCulture, $"{SelectedCount} selected");

    public IReadOnlyList<T> Selected => Shown.Where(i => i.IsSelected).ToList();

    protected override int ItemCount => _items.Count;

    protected abstract IReadOnlyList<SelectionGroupViewModel<T>> SelectionGroups { get; }

    internal void OnSelectionChanged()
    {
        if (_isSelecting)
        {
            return;
        }

        SelectedCount = Selected.Count;
        foreach (var group in SelectionGroups)
        {
            group.Refresh();
        }

        OnSelected();
    }

    protected abstract void OnSelected();

    protected void SetItems(IEnumerable<T> items) => _items = items.ToList();

    protected override void Clear() => _items = [];

    protected void RemoveItems(IReadOnlyCollection<T> items)
    {
        _items.RemoveAll(items.Contains);
        SetSelected(items, false);
    }

    protected void DeselectHidden(IEnumerable<T> shown)
    {
        _isSelecting = true;
        foreach (var item in _items.Except(shown))
        {
            item.IsSelected = false;
        }

        _isSelecting = false;
    }

    protected void UpdateShown()
    {
        Shown = SelectionGroups.SelectMany(g => g.Items).ToList();
        UpdateEmpty(Shown.Count);
        OnSelectionChanged();
    }

    protected override void OnFiltersChanged() => OnPropertyChanged(nameof(ShowsFilters));

    [RelayCommand]
    private void SelectAll() => SetSelected(Shown, true);

    [RelayCommand]
    protected void ClearSelection() => SetSelected(_items, false);

    private void SetSelected(IEnumerable<T> items, bool selected)
    {
        _isSelecting = true;
        try
        {
            foreach (var item in items)
            {
                item.IsSelected = selected;
            }
        }
        finally
        {
            _isSelecting = false;
        }

        OnSelectionChanged();
    }
}

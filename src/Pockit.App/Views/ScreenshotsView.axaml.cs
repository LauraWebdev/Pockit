using System;
using System.ComponentModel;
using System.Linq;
using System.Threading;
using System.Windows.Input;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using Pockit.App.Controls;
using Pockit.App.ViewModels;

namespace Pockit.App.Views;

public partial class ScreenshotsView : UserControl
{
    private ScreenshotsViewModel? _vm;
    private ScreenshotViewerViewModel? _viewer;
    private CancellationTokenSource? _transition;

    public ScreenshotsView()
    {
        InitializeComponent();
        Body.SizeChanged += (_, _) => UpdateWidth();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_vm is not null)
        {
            _vm.PropertyChanged -= OnViewModelPropertyChanged;
        }

        _vm = DataContext as ScreenshotsViewModel;
        if (_vm is not null)
        {
            _vm.PropertyChanged += OnViewModelPropertyChanged;
        }

        ShowViewer(animate: false);
        UpdateWidth();
    }

    // Shortcuts
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        // Ignore while in inputs
        if (e.Handled || e.Source is TextBox || _vm is null || _vm.IsViewing)
        {
            return;
        }

        ICommand? command = (e.Key, e.KeyModifiers) switch
        {
            (Key.Escape, KeyModifiers.None) => _vm.ClearSelectionCommand,
            (Key.A, KeyModifiers.Control) => _vm.SelectAllCommand,
            (Key.C, KeyModifiers.Control) => _vm.CopySelectedCommand,
            (Key.Delete, KeyModifiers.None) => _vm.DeleteSelectedCommand,
            _ => null,
        };

        if (command?.CanExecute(null) == true)
        {
            command.Execute(null);
            e.Handled = true;
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ScreenshotsViewModel.Viewer))
        {
            ShowViewer(animate: true);
        }
    }

    private async void ShowViewer(bool animate)
    {
        var viewer = _vm?.Viewer;
        if (viewer == _viewer)
        {
            return;
        }

        var closed = _viewer;
        _viewer = viewer;
        _transition?.Cancel();
        _transition = new CancellationTokenSource();

        Control to = viewer is null ? List : ViewerHost;
        (viewer is null ? ViewerHost : (Control)List).IsVisible = false;
        ViewerHost.Content = viewer;
        to.IsVisible = true;
        if (viewer is null)
        {
            FocusTile(closed?.Current);
        }

        if (animate)
        {
            var kind = viewer is null ? PageTransitionKind.DrillOut : PageTransitionKind.DrillIn;
            await new FluentPageTransition(kind).Start(null, to, viewer is not null, _transition.Token);
        }
    }

    private void FocusTile(ScreenshotItemViewModel? item)
    {
        if (item is not null)
        {
            List.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.CommandParameter == item)?.Focus();
        }
    }

    private void UpdateWidth()
    {
        if (DataContext is ScreenshotsViewModel vm && Body.Bounds.Width > 0)
        {
            vm.AvailableWidth = Body.Bounds.Width;
        }
    }
}

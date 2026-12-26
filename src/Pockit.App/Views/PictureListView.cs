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

public abstract class PictureListView : UserControl
{
    private INotifyPropertyChanged? _vm;
    private IPictureViewer? _viewer;
    private CancellationTokenSource? _transition;

    protected abstract IPictureViewer? Viewer { get; }

    protected abstract ICommand? Shortcut(Key key, KeyModifiers modifiers);

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_vm is not null)
        {
            _vm.PropertyChanged -= OnViewModelPropertyChanged;
        }

        _vm = DataContext as INotifyPropertyChanged;
        if (_vm is not null)
        {
            _vm.PropertyChanged += OnViewModelPropertyChanged;
        }

        ShowViewer(animate: false);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        // Ignore Shortcuts while in inputs
        if (e.Handled || e.Source is TextBox || Viewer is not null)
        {
            return;
        }

        if (Shortcut(e.Key, e.KeyModifiers) is { } command && command.CanExecute(null))
        {
            command.Execute(null);
            e.Handled = true;
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Viewer))
        {
            ShowViewer(animate: true);
        }
    }

    private async void ShowViewer(bool animate)
    {
        var viewer = Viewer;
        if (viewer == _viewer || this.FindControl<Control>("List") is not { } list || this.FindControl<ContentControl>("ViewerHost") is not { } host)
        {
            return;
        }

        var closed = _viewer;
        _viewer = viewer;
        _transition?.Cancel();
        _transition = new CancellationTokenSource();

        var to = viewer is null ? list : host;
        (viewer is null ? host : list).IsVisible = false;
        host.Content = viewer;
        to.IsVisible = true;
        if (closed is not null && viewer is null)
        {
            list.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.CommandParameter == closed.Current)?.Focus();
        }

        if (animate)
        {
            var kind = viewer is null ? PageTransitionKind.DrillOut : PageTransitionKind.DrillIn;
            await new FluentPageTransition(kind).Start(null, to, viewer is not null, _transition.Token);
        }
    }
}

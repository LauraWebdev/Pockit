using System.Windows.Input;
using Avalonia.Input;
using Pockit.App.ViewModels;

namespace Pockit.App.Views;

public partial class CameraView : PictureListView
{
    public CameraView()
    {
        InitializeComponent();
    }

    protected override IPictureViewer? Viewer => (DataContext as CameraViewModel)?.Viewer;

    protected override ICommand? Shortcut(Key key, KeyModifiers modifiers) => (key, modifiers, DataContext) switch
    {
        (Key.A, KeyModifiers.Control, CameraViewModel vm) => vm.SelectAllCommand,
        (Key.C, KeyModifiers.Control, CameraViewModel vm) => vm.CopySelectedCommand,
        _ => null,
    };
}

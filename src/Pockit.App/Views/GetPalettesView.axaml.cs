using System;
using Avalonia.Controls;
using Pockit.App.ViewModels;

namespace Pockit.App.Views;

public partial class GetPalettesView : UserControl
{
    public GetPalettesView()
    {
        InitializeComponent();
        Body.SizeChanged += (_, _) => UpdateColumns();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        UpdateColumns();
    }

    private void UpdateColumns()
    {
        if (DataContext is GetPalettesViewModel vm && Body.Bounds.Width > 0)
        {
            vm.Columns = PaletteRows.ColumnsFor(Body.Bounds.Width);
        }
    }
}

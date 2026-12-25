using Avalonia.Controls;
using Avalonia.Input;

namespace NetWorth.App;

/// <summary>The Fixed costs screen. The logic is in the view model; this scrolls the table by the
/// keyboard and stacks the panels on a narrow window.</summary>
public partial class FixedCostsView : UserControl
{
    // Below this width the side panel moves under the table.
    private const double StackBelowWidth = 1040;

    // One arrow key moves the table about one column.
    private const double ScrollStep = 80;

    public FixedCostsView()
    {
        InitializeComponent();
        Layout.SizeChanged += (_, args) => LayoutPanels(args.NewSize.Width);
    }

    // A ScrollViewer does nothing with the arrow keys by itself.
    private void CostScrollKeyDown(object? sender, KeyEventArgs e)
    {
        var step = e.Key switch { Key.Right => ScrollStep, Key.Left => -ScrollStep, _ => 0 };
        if (step == 0)
            return;

        var furthest = Math.Max(0, CostScroll.Extent.Width - CostScroll.Viewport.Width);
        CostScroll.Offset = CostScroll.Offset.WithX(Math.Clamp(CostScroll.Offset.X + step, 0, furthest));
        e.Handled = true;
    }

    private void LayoutPanels(double width)
    {
        var stacked = width < StackBelowWidth;
        Layout.ColumnDefinitions = new ColumnDefinitions(stacked ? "*" : "2*,*");
        Layout.RowDefinitions = new RowDefinitions(stacked ? "Auto,Auto" : "*");
        Grid.SetRow(SidePanel, stacked ? 1 : 0);
        Grid.SetColumn(SidePanel, stacked ? 0 : 1);
    }
}

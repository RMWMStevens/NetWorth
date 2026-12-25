using Avalonia.Controls;

namespace NetWorth.App;

/// <summary>The Fixed costs screen. The logic is in the view model; this stacks the panels on a
/// narrow window.</summary>
public partial class FixedCostsView : UserControl
{
    // Below this width the side panel moves under the table.
    private const double StackBelowWidth = 1040;

    public FixedCostsView()
    {
        InitializeComponent();
        Layout.SizeChanged += (_, args) => LayoutPanels(args.NewSize.Width);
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

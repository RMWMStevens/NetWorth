using Avalonia.Controls;

namespace NetWorth.App;

/// <summary>The Shared account screen. The logic is in the view model; this only stacks the panels on a narrow window.</summary>
public partial class SharedAccountView : UserControl
{
    // Below this width the costs move under the split.
    private const double StackBelowWidth = 1040;

    public SharedAccountView()
    {
        InitializeComponent();
        SizeChanged += (_, args) => LayoutPanels(args.NewSize.Width);
    }

    private void LayoutPanels(double width)
    {
        var stacked = width < StackBelowWidth;
        Layout.ColumnDefinitions = new ColumnDefinitions(stacked ? "*" : "*,*");
        Layout.RowDefinitions = new RowDefinitions(stacked ? "Auto,Auto" : "Auto");
        Grid.SetRow(CostsPanel, stacked ? 1 : 0);
        Grid.SetColumn(CostsPanel, stacked ? 0 : 1);
    }
}

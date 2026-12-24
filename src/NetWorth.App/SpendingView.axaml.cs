using Avalonia.Controls;
using Avalonia.Interactivity;

namespace NetWorth.App;

/// <summary>The Spending screen. The logic is in the view model; this forwards the clicks and
/// stacks the panels on a narrow window.</summary>
public partial class SpendingView : UserControl
{
    // Below this width the picked category moves under the category table. Side by side the table
    // gets seven twelfths of the width, and its rows need about 550 px.
    private const double StackBelowWidth = 1040;

    public SpendingView()
    {
        InitializeComponent();
        Layout.SizeChanged += (_, args) => LayoutPanels(args.NewSize.Width);
    }

    private SpendingViewModel Model => (SpendingViewModel)DataContext!;

    private void ToggleTableClick(object? sender, RoutedEventArgs e) => Model.ToggleTable();

    private void LayoutPanels(double width)
    {
        var stacked = width < StackBelowWidth;
        Layout.ColumnDefinitions = new ColumnDefinitions(stacked ? "*" : "7*,5*");
        Layout.RowDefinitions = new RowDefinitions(stacked ? "Auto,Auto" : "*");
        Grid.SetRow(DetailPanel, stacked ? 1 : 0);
        Grid.SetColumn(DetailPanel, stacked ? 0 : 1);
    }
}

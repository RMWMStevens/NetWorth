using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace NetWorth.App;

/// <summary>The Spending screen. The logic is in the view model; this forwards the clicks and
/// stacks the panels on a narrow window.</summary>
public partial class SpendingView : UserControl
{
    // Below this width the picked category moves under the category table. Side by side the table
    // gets seven twelfths of the width, and its rows need about 550 px.
    private const double StackBelowWidth = 1040;

    // One arrow key moves the twelve-month table about one month column.
    private const double ScrollStep = 80;

    public SpendingView()
    {
        InitializeComponent();
        Layout.SizeChanged += (_, args) => LayoutPanels(args.NewSize.Width);
    }

    private SpendingViewModel Model => (SpendingViewModel)DataContext!;

    private void ToggleTableClick(object? sender, RoutedEventArgs e) => Model.ToggleTable();

    // A ScrollViewer does nothing with the arrow keys by itself.
    private void YearScrollKeyDown(object? sender, KeyEventArgs e) => ScrollSideways(YearScroll, e);

    private void MovedScrollKeyDown(object? sender, KeyEventArgs e) => ScrollSideways(MovedScroll, e);

    private static void ScrollSideways(ScrollViewer scroll, KeyEventArgs e)
    {
        var step = e.Key switch { Key.Right => ScrollStep, Key.Left => -ScrollStep, _ => 0 };
        if (step == 0)
            return;

        var furthest = Math.Max(0, scroll.Extent.Width - scroll.Viewport.Width);
        scroll.Offset = scroll.Offset.WithX(Math.Clamp(scroll.Offset.X + step, 0, furthest));
        e.Handled = true;
    }

    private void LayoutPanels(double width)
    {
        var stacked = width < StackBelowWidth;
        Layout.ColumnDefinitions = new ColumnDefinitions(stacked ? "*" : "7*,5*");
        Layout.RowDefinitions = new RowDefinitions(stacked ? "Auto,Auto" : "*");
        Grid.SetRow(DetailPanel, stacked ? 1 : 0);
        Grid.SetColumn(DetailPanel, stacked ? 0 : 1);
    }
}

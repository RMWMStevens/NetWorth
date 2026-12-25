using Avalonia.Controls;
using Avalonia.Interactivity;

namespace NetWorth.App;

/// <summary>The Transactions screen. The logic is in the view model; this forwards the clicks and
/// stacks the panels on a narrow window.</summary>
public partial class TransactionsView : UserControl
{
    // Below this width the correction panel moves under the table. Side by side the table gets
    // three fifths of the width, as in the overview.
    private const double StackBelowWidth = 1040;

    // The least height of the table: the title, the search box, the column names and two payments.
    private const double MinTableHeight = 250;

    public TransactionsView()
    {
        InitializeComponent();
        Layout.SizeChanged += (_, args) => LayoutPanels(args.NewSize.Width);
        CorrectionContent.SizeChanged += (_, _) => LayoutPanels(Layout.Bounds.Width);
    }

    private TransactionsViewModel Model => (TransactionsViewModel)DataContext!;

    private void OnlyThisOneClick(object? sender, RoutedEventArgs e) => Model.ApplyOnlyThisOne();

    private void AlwaysClick(object? sender, RoutedEventArgs e) => Model.ApplyAlways();

    private void NextClick(object? sender, RoutedEventArgs e) => Model.SelectNextWaiting();

    private void LayoutPanels(double width)
    {
        var stacked = width < StackBelowWidth;
        Layout.ColumnDefinitions = new ColumnDefinitions(stacked ? "*" : "3*,2*");
        Layout.RowDefinitions = new RowDefinitions(stacked ? "*,Auto" : "*");
        Grid.SetRow(CorrectionPanel, stacked ? 1 : 0);
        Grid.SetColumn(CorrectionPanel, stacked ? 0 : 1);

        // The correction panel always gets its full height, so it has no scrolling of its own. On
        // a window too short for that and the table, the window scrolls the whole page.
        var panel = CorrectionContent.Bounds.Height
            + CorrectionPanel.Padding.Top + CorrectionPanel.Padding.Bottom
            + CorrectionPanel.BorderThickness.Top + CorrectionPanel.BorderThickness.Bottom;
        MinHeight = stacked ? MinTableHeight + Layout.RowSpacing + panel : Math.Max(MinTableHeight, panel);
    }
}

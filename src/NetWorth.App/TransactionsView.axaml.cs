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

    public TransactionsView()
    {
        InitializeComponent();
        Layout.SizeChanged += (_, args) => LayoutPanels(args.NewSize.Width);
    }

    private TransactionsViewModel Model => (TransactionsViewModel)DataContext!;

    private void OnlyThisOneClick(object? sender, RoutedEventArgs e) => Model.ApplyOnlyThisOne();

    private void AlwaysClick(object? sender, RoutedEventArgs e) => Model.ApplyAlways();

    private void LayoutPanels(double width)
    {
        var stacked = width < StackBelowWidth;
        Layout.ColumnDefinitions = new ColumnDefinitions(stacked ? "*" : "3*,2*");
        // Stacked, both panels get a star row, so the list and the panel each scroll inside a
        // bounded height at any window height. An Auto row measures its child with unbounded
        // height: the panel then lays out at its full content height and its save buttons fall
        // off a short window.
        Layout.RowDefinitions = new RowDefinitions(stacked ? "*,*" : "*");
        Grid.SetRow(CorrectionPanel, stacked ? 1 : 0);
        Grid.SetColumn(CorrectionPanel, stacked ? 0 : 1);
    }
}

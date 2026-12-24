using Avalonia.Controls;
using Avalonia.Interactivity;

namespace NetWorth.App;

/// <summary>The Overview screen. The logic is in the view model; this forwards the clicks and
/// stacks the panels on a narrow window.</summary>
public partial class OverviewView : UserControl
{
    // Below this width the accounts panel moves under the chart. Side by side it gets two fifths
    // of the width, and its table needs about 410 px: the IBAN, the owner, and the date and balance
    // columns at their text width, plus the panel's padding.
    private const double StackBelowWidth = 1040;

    public OverviewView()
    {
        InitializeComponent();
        ChartsAndAccounts.SizeChanged += (_, args) => LayoutPanels(args.NewSize.Width);
    }

    private OverviewViewModel Model => (OverviewViewModel)DataContext!;

    private void ToggleTableClick(object? sender, RoutedEventArgs e) => Model.ToggleTable();

    private void LayoutPanels(double width)
    {
        var stacked = width < StackBelowWidth;
        ChartsAndAccounts.ColumnDefinitions = new ColumnDefinitions(stacked ? "*" : "3*,2*");
        ChartsAndAccounts.RowDefinitions = new RowDefinitions(stacked ? "Auto,Auto" : "*");
        Grid.SetRow(AccountsPanel, stacked ? 1 : 0);
        Grid.SetColumn(AccountsPanel, stacked ? 0 : 1);
    }
}

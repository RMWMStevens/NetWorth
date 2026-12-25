using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace NetWorth.App;

/// <summary>The Overview screen. The logic is in the view model; this forwards the clicks and
/// stacks the panels on a narrow window.</summary>
public partial class OverviewView : UserControl
{
    // Below this width the lists move under the charts. Side by side they get two fifths of the
    // width, and the account table needs about 410 px: the IBAN, the owner, and the date and balance
    // columns at their text width, plus the panel's padding.
    private const double StackBelowWidth = 1040;

    // Below this width of their column, what to look at goes under income against spending: next
    // to the 300 px panel the chart of twelve months would get too narrow.
    private const double NoticesBelowWidth = 600;

    // Below this width of their column the forecast goes under the net worth chart, so that one
    // keeps room for its months next to the 360 px panel.
    private const double ForecastBelowWidth = 780;

    public OverviewView()
    {
        InitializeComponent();
        ChartsAndAccounts.SizeChanged += (_, args) => LayoutPanels(args.NewSize.Width);
        ChartAndForecast.SizeChanged += (_, args) => LayoutForecast(args.NewSize.Width);
        FlowsAndNotices.SizeChanged += (_, args) => LayoutNotices(args.NewSize.Width);
    }

    private OverviewViewModel Model => (OverviewViewModel)DataContext!;

    private void ToggleTableClick(object? sender, RoutedEventArgs e) => Model.ToggleTable();

    private void ToggleFlowTableClick(object? sender, RoutedEventArgs e) => Model.ToggleFlowTable();

    private void ToggleForecastTableClick(object? sender, RoutedEventArgs e) => Model.ToggleForecastTable();

    private void LayoutForecast(double width)
    {
        var below = width < ForecastBelowWidth;
        Grid.SetRow(ForecastBox, below ? 1 : 0);
        Grid.SetColumn(ForecastBox, below ? 0 : 1);
        ForecastBox.Width = below ? double.NaN : 360;
        ForecastBox.Margin = below ? new Thickness(0, 12, 0, 0) : new Thickness(12, 0, 0, 0);
    }

    private void LayoutPanels(double width)
    {
        var stacked = width < StackBelowWidth;
        ChartsAndAccounts.ColumnDefinitions = new ColumnDefinitions(stacked ? "*" : "3*,2*");
        ChartsAndAccounts.RowDefinitions = new RowDefinitions(stacked ? "Auto,Auto" : "*");
        Grid.SetRow(ListsColumn, stacked ? 1 : 0);
        Grid.SetColumn(ListsColumn, stacked ? 0 : 1);
    }

    private void LayoutNotices(double width)
    {
        var below = width < NoticesBelowWidth;
        Grid.SetRow(NoticesPanel, below ? 1 : 0);
        Grid.SetColumn(NoticesPanel, below ? 0 : 1);
        NoticesPanel.Width = below ? double.NaN : 300;
        NoticesPanel.Margin = below ? new Thickness(0, 12, 0, 0) : new Thickness(12, 0, 0, 0);
    }
}

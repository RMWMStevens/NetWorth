using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace NetWorth.App;

/// <summary>The Overview screen. The logic is in the view model; this forwards the clicks and
/// lays the strip and the panels out for the width of the window.</summary>
public partial class OverviewView : UserControl
{
    // Below this content width the charts and the lists stack under each other, as the narrow
    // mockup draws them. Above it three charts sit in a row and three lists under them.
    private const double StackBelowWidth = 1000;

    // Below this content width the strip takes two columns; above it the cells sit in one row.
    private const double StripNarrowBelowWidth = 900;

    public OverviewView()
    {
        InitializeComponent();
        ChartsRow.SizeChanged += (_, args) => LayoutCharts(args.NewSize.Width);
        ListsRow.SizeChanged += (_, args) => LayoutLists(args.NewSize.Width);
        // The UniformGrid counts and arranges the visible cells itself; only the shape changes
        // with the width.
        Strip.SizeChanged += (_, args) =>
        {
            var narrow = args.NewSize.Width < StripNarrowBelowWidth;
            Strip.Rows = narrow ? 0 : 1;
            Strip.Columns = narrow ? 2 : 0;
        };
    }

    private OverviewViewModel Model => (OverviewViewModel)DataContext!;

    private void ToggleTableClick(object? sender, RoutedEventArgs e) => Model.ToggleTable();

    private void ToggleFlowTableClick(object? sender, RoutedEventArgs e) => Model.ToggleFlowTable();

    private void ToggleForecastTableClick(object? sender, RoutedEventArgs e) => Model.ToggleForecastTable();

    private void LayoutCharts(double width)
    {
        var stacked = width < StackBelowWidth;
        ChartsRow.ColumnDefinitions = new ColumnDefinitions(stacked ? "*" : "2*,*,*");
        ChartsRow.RowDefinitions = new RowDefinitions(stacked ? "Auto,Auto,Auto" : "Auto");
        Place(stacked, ChartPanel, FlowsPanel, ForecastBox);
    }

    private void LayoutLists(double width)
    {
        var stacked = width < StackBelowWidth;
        ListsRow.ColumnDefinitions = new ColumnDefinitions(stacked ? "*" : "*,*,*");
        ListsRow.RowDefinitions = new RowDefinitions(stacked ? "Auto,Auto,Auto" : "Auto");
        Place(stacked, AccountsPanel, SpendingPanel, NoticesPanel);
    }

    private static void Place(bool stacked, params Border[] panels)
    {
        for (var index = 0; index < panels.Length; index++)
        {
            Grid.SetRow(panels[index], stacked ? index : 0);
            Grid.SetColumn(panels[index], stacked ? 0 : index);
        }
    }
}

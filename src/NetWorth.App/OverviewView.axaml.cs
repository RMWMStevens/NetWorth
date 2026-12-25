using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;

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
        // A panel that appears or disappears changes the columns its row divides over. The layout
        // waits for the next turn: setting the columns inside the property notification re-enters it.
        foreach (var panel in new[] { FlowsPanel, ForecastBox })
        {
            panel.PropertyChanged += (_, args) =>
            {
                if (args.Property == IsVisibleProperty)
                {
                    Dispatcher.UIThread.Post(() => LayoutCharts(ChartsRow.Bounds.Width));
                }
            };
        }

        foreach (var panel in new[] { SpendingPanel, NoticesPanel })
        {
            panel.PropertyChanged += (_, args) =>
            {
                if (args.Property == IsVisibleProperty)
                {
                    Dispatcher.UIThread.Post(() => LayoutLists(ListsRow.Bounds.Width));
                }
            };
        }
    }

    private OverviewViewModel Model => (OverviewViewModel)DataContext!;

    private void ToggleTableClick(object? sender, RoutedEventArgs e) => Model.ToggleTable();

    private void ToggleFlowTableClick(object? sender, RoutedEventArgs e) => Model.ToggleFlowTable();

    private void ToggleForecastTableClick(object? sender, RoutedEventArgs e) => Model.ToggleForecastTable();

    private void LayoutCharts(double width)
    {
        var stacked = width < StackBelowWidth;
        var panels = new[] { ChartPanel, FlowsPanel, ForecastBox };
        var visible = panels.Where(panel => panel.IsVisible).ToList();
        ChartsRow.ColumnDefinitions = new ColumnDefinitions(
            stacked ? "*" : string.Join(',', visible.Select((panel, index) => index == 0 ? "2*" : "*")));
        ChartsRow.RowDefinitions = new RowDefinitions(
            stacked ? string.Join(',', Enumerable.Repeat("Auto", visible.Count)) : "Auto");
        Place(stacked, panels, visible);
    }

    private void LayoutLists(double width)
    {
        var stacked = width < StackBelowWidth;
        var panels = new[] { AccountsPanel, SpendingPanel, NoticesPanel };
        var visible = panels.Where(panel => panel.IsVisible).ToList();
        // The spending list takes the largest share, so its bars stay wide enough to read, and the
        // accounts a larger one, so their names fit; the notices wrap.
        ListsRow.ColumnDefinitions = new ColumnDefinitions(
            stacked ? "*" : string.Join(',', visible.Select(panel =>
                ReferenceEquals(panel, SpendingPanel) ? "1.8*"
                : ReferenceEquals(panel, AccountsPanel) ? "1.4*"
                : "0.8*")));
        ListsRow.RowDefinitions = new RowDefinitions(
            stacked ? string.Join(',', Enumerable.Repeat("Auto", visible.Count)) : "Auto");
        Place(stacked, panels, visible);
    }

    // Every panel gets a cell that exists: the visible ones in their own column, a hidden one in
    // the first, so a measure always finds its column among the definitions.
    private static void Place(bool stacked, Border[] panels, List<Border> visible)
    {
        for (var index = 0; index < panels.Length; index++)
        {
            var cell = visible.IndexOf(panels[index]);
            Grid.SetRow(panels[index], stacked && cell >= 0 ? cell : 0);
            Grid.SetColumn(panels[index], !stacked && cell >= 0 ? cell : 0);
        }
    }
}

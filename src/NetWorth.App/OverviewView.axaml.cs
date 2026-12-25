using System.ComponentModel;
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

    // Below this content width the strip takes two columns, with the net worth over the full
    // width; above it the cells sit in one row of equal columns with a line between.
    private const double StripNarrowBelowWidth = 900;

    private OverviewViewModel? _model;

    public OverviewView()
    {
        InitializeComponent();
        ChartsRow.SizeChanged += (_, args) => LayoutCharts(args.NewSize.Width);
        ListsRow.SizeChanged += (_, args) => LayoutLists(args.NewSize.Width);
        Strip.SizeChanged += (_, args) => LayoutStrip(args.NewSize.Width);
        DataContextChanged += OnDataContextChanged;
    }

    private Border[] StripCells => [StripNetWorth, StripIn12, StripLeftOver, StripMoved, StripSavings, StripFixed, StripExpected];

    private OverviewViewModel Model => (OverviewViewModel)DataContext!;

    private void ToggleTableClick(object? sender, RoutedEventArgs e) => Model.ToggleTable();

    private void ToggleFlowTableClick(object? sender, RoutedEventArgs e) => Model.ToggleFlowTable();

    private void ToggleForecastTableClick(object? sender, RoutedEventArgs e) => Model.ToggleForecastTable();

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (_model is not null)
        {
            _model.PropertyChanged -= OnModelChanged;
        }

        _model = DataContext as OverviewViewModel;
        if (_model is not null)
        {
            _model.PropertyChanged += OnModelChanged;
        }

        LayoutStrip(Strip.Bounds.Width);
    }

    // The moved cell appears and disappears with its payment, so the strip lays out again.
    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(OverviewViewModel.HasMoved))
        {
            LayoutStrip(Strip.Bounds.Width);
        }
    }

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

    private void LayoutStrip(double width)
    {
        var cells = StripCells.Where(cell => cell.IsVisible).ToList();
        if (cells.Count == 0)
        {
            return;
        }

        if (width >= StripNarrowBelowWidth)
        {
            // One row of equal columns, with a line between the cells.
            Strip.ColumnDefinitions = new ColumnDefinitions(string.Join(',', Enumerable.Repeat("*", cells.Count)));
            Strip.RowDefinitions = new RowDefinitions("Auto");
            for (var index = 0; index < cells.Count; index++)
            {
                Grid.SetRow(cells[index], 0);
                Grid.SetColumn(cells[index], index);
                Grid.SetColumnSpan(cells[index], 1);
                cells[index].BorderThickness = index == 0 ? new Thickness(0) : new Thickness(1, 0, 0, 0);
            }
        }
        else
        {
            // Two columns, the net worth over the full width, without lines between.
            var rows = 1 + (cells.Count / 2);
            Strip.ColumnDefinitions = new ColumnDefinitions("*,*");
            Strip.RowDefinitions = new RowDefinitions(string.Join(',', Enumerable.Repeat("Auto", rows)));
            for (var index = 0; index < cells.Count; index++)
            {
                Grid.SetRow(cells[index], index == 0 ? 0 : 1 + ((index - 1) / 2));
                Grid.SetColumn(cells[index], index == 0 ? 0 : (index - 1) % 2);
                Grid.SetColumnSpan(cells[index], index == 0 ? 2 : 1);
                cells[index].BorderThickness = new Thickness(0);
            }
        }
    }
}

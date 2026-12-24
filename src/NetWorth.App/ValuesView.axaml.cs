using Avalonia.Controls;
using Avalonia.Interactivity;

namespace NetWorth.App;

/// <summary>The Values screen. The logic is in the view model; this forwards the clicks and stacks
/// the panels on a narrow window.</summary>
public partial class ValuesView : UserControl
{
    // Below this width the 1 January table moves under the values.
    private const double StackBelowWidth = 1040;

    // Below this width the values table has no room for "In net worth".
    private const double NarrowPanelWidth = 560;

    public ValuesView()
    {
        InitializeComponent();
        Layout.SizeChanged += (_, args) => LayoutPanels(args.NewSize.Width);
        ValuesPanel.SizeChanged += (_, args) => ValuesPanel.Classes.Set("narrow", args.NewSize.Width < NarrowPanelWidth);
    }

    private ValuesViewModel Model => (ValuesViewModel)DataContext!;

    private void SaveClick(object? sender, RoutedEventArgs e) => Model.Save();

    private void RemoveClick(object? sender, RoutedEventArgs e) => Model.Remove();

    private void LayoutPanels(double width)
    {
        var stacked = width < StackBelowWidth;
        Layout.ColumnDefinitions = new ColumnDefinitions(stacked ? "*" : "7*,5*");
        Layout.RowDefinitions = new RowDefinitions(stacked ? "Auto,Auto" : "Auto");
        Grid.SetRow(JanuaryPanel, stacked ? 1 : 0);
        Grid.SetColumn(JanuaryPanel, stacked ? 0 : 1);
    }
}

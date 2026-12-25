using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace NetWorth.App;

/// <summary>The Household screen. The logic is in the view model; this forwards the clicks and lays out the panels.</summary>
public partial class HouseholdView : UserControl
{
    // Below this width the form and the people go under the tables, so no table gets too narrow.
    private const double SideBySide = 1400;

    public HouseholdView()
    {
        InitializeComponent();
        SizeChanged += (_, args) => Arrange(args.NewSize.Width >= SideBySide);
        // A warning that appears under the box in focus scrolls into view, so it is read before Save.
        // Posted: during the layout pass the scroll viewer does not know its new extent yet.
        NoteText.SizeChanged += (_, _) => Dispatcher.UIThread.Post(() => NoteText.BringIntoView());
    }

    private HouseholdViewModel Model => (HouseholdViewModel)DataContext!;

    private void Arrange(bool wide)
    {
        // As many rows as are used: an empty row would still take the space between rows.
        var rows = wide ? 3 : 5;
        if (Layout.RowDefinitions.Count != rows)
        {
            Layout.RowDefinitions = [.. Enumerable.Range(0, rows).Select(_ => new RowDefinition(GridLength.Auto))];
        }

        Place(AccountsPanel, 0, 0, wide ? 1 : 2);
        Place(ChangePanel, wide ? 0 : 1, wide ? 1 : 0, wide ? 1 : 2);
        Place(OwnIbansPanel, wide ? 1 : 2, 0, wide ? 1 : 2);
        Place(PeoplePanel, wide ? 1 : 3, wide ? 1 : 0, wide ? 1 : 2);
        Place(BottomPanels, wide ? 2 : 4, 0, 2);
    }

    private static void Place(Control panel, int row, int column, int columnSpan)
    {
        Grid.SetRow(panel, row);
        Grid.SetColumn(panel, column);
        Grid.SetColumnSpan(panel, columnSpan);
    }

    private void SaveClick(object? sender, RoutedEventArgs e) => Model.Save();

    private void SaveNamesClick(object? sender, RoutedEventArgs e) => Model.SaveNames();

    private void AddOwnIbanClick(object? sender, RoutedEventArgs e) => Model.AddOwnIban();

    private void RemoveOwnIbanClick(object? sender, RoutedEventArgs e) => Model.RemoveOwnIban();
}

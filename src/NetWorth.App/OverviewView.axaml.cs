using Avalonia.Controls;
using Avalonia.Interactivity;

namespace NetWorth.App;

/// <summary>The Overview screen. The logic is in the view model; this only forwards the clicks.</summary>
public partial class OverviewView : UserControl
{
    public OverviewView() => InitializeComponent();

    private OverviewViewModel Model => (OverviewViewModel)DataContext!;

    private void ToggleTableClick(object? sender, RoutedEventArgs e) => Model.ToggleTable();
}

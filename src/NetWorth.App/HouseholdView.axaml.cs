using Avalonia.Controls;
using Avalonia.Interactivity;

namespace NetWorth.App;

/// <summary>The Household screen. The logic is in the view model; this only forwards the clicks.</summary>
public partial class HouseholdView : UserControl
{
    public HouseholdView() => InitializeComponent();

    private HouseholdViewModel Model => (HouseholdViewModel)DataContext!;

    private void SaveClick(object? sender, RoutedEventArgs e) => Model.Save();

    private void AddOwnIbanClick(object? sender, RoutedEventArgs e) => Model.AddOwnIban();

    private void RemoveOwnIbanClick(object? sender, RoutedEventArgs e) => Model.RemoveOwnIban();
}

using Avalonia.Controls;
using Avalonia.Interactivity;

namespace NetWorth.App;

/// <summary>The Import screen. The pickers need a window, so the clicks live here; the logic is in the view model.</summary>
public partial class ImportView : UserControl
{
    public ImportView() => InitializeComponent();

    private ImportViewModel Model => (ImportViewModel)DataContext!;

    private async void PickFilesClick(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not Window window)
        {
            return;
        }

        var paths = await Pickers.CsvFiles(window, Model.Texts.PickFiles, Model.Texts.CsvFileFilter);
        if (paths.Count > 0)
        {
            Model.UseFiles(paths);
        }
    }

    private void ImportClick(object? sender, RoutedEventArgs e) => Model.Import();
}

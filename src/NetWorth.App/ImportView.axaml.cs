using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;

namespace NetWorth.App;

/// <summary>The Import screen. The pickers and the drop need a window, so those live here; the logic is in the view model.</summary>
public partial class ImportView : UserControl
{
    // Below this width the files and the new accounts stack instead of standing side by side.
    private const double WideEnough = 1400;

    public ImportView()
    {
        InitializeComponent();
        SizeChanged += (_, args) => ApplyColumns(args.NewSize.Width);
        // The drag events are attached through DragDrop, not as events on the control.
        DragDrop.AddDragOverHandler(DropArea, DropAreaDragOver);
        DragDrop.AddDropHandler(DropArea, DropAreaDrop);
    }

    private ImportViewModel Model => (ImportViewModel)DataContext!;

    // On a wide window the files and the new accounts stand side by side; narrower, they stack,
    // so the order stays top to bottom: the files, then the new accounts, then Import.
    private void ApplyColumns(double width)
    {
        var wide = width >= WideEnough;
        Columns.ColumnDefinitions = new ColumnDefinitions(wide ? "7*,5*" : "*");
        Columns.RowDefinitions = new RowDefinitions(wide ? "Auto" : "Auto,Auto");
        Grid.SetColumn(RightCell, wide ? 1 : 0);
        Grid.SetRow(RightCell, wide ? 0 : 1);
    }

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

    private void DropAreaDragOver(object? sender, DragEventArgs e)
    {
        e.DragEffects = e.DataTransfer.Formats.Contains(DataFormat.File) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    // A dropped file goes through the same checks as a picked one: both end in UseFiles.
    private void DropAreaDrop(object? sender, DragEventArgs e)
    {
        var paths = e.DataTransfer.Items
            .Select(item => item.TryGetRaw(DataFormat.File) as IStorageItem)
            .Where(item => item is not null)
            .Select(item => item!.Path)
            .Where(uri => uri.IsFile)
            .Select(uri => uri.LocalPath)
            .ToList();
        if (paths.Count > 0)
        {
            Model.UseFiles(paths);
        }

        e.Handled = true;
    }

    private void ImportClick(object? sender, RoutedEventArgs e) => Model.Import();

    private void ShowOverviewClick(object? sender, RoutedEventArgs e) => Model.RequestOverview();

    private void LookAtActionClick(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is LookAtEntry { AccountId: { } id })
        {
            Model.RequestHousehold(id);
        }
    }
}

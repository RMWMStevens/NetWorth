using Avalonia.Controls;
using Avalonia.Platform.Storage;

namespace NetWorth.App;

/// <summary>The system pickers for a folder, a backup file and CSV files.</summary>
internal static class Pickers
{
    /// <summary>The system picker for a folder. Cancel gives null.</summary>
    public static async Task<string?> Folder(Window owner, string title)
    {
        var folders = await owner.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = title, AllowMultiple = false });
        return folders.Count > 0 ? folders[0].TryGetLocalPath() : null;
    }

    /// <summary>The system picker for a backup file. Cancel gives null.</summary>
    public static async Task<string?> BackupFile(Window owner, string title, string filterName)
    {
        var files = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType(filterName) { Patterns = ["*.bak"] }],
        });
        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
    }

    /// <summary>The system picker for CSV files. Cancel gives an empty list; an item without a local path is skipped.</summary>
    public static async Task<IReadOnlyList<string>> CsvFiles(Window owner, string title, string filterName)
    {
        var files = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = true,
            FileTypeFilter = [new FilePickerFileType(filterName) { Patterns = ["*.csv"] }],
        });
        return files.Select(file => file.TryGetLocalPath()).Where(path => path is not null).Cast<string>().ToList();
    }
}

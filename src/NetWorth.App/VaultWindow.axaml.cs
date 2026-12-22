using Avalonia.Controls;
using Avalonia.Interactivity;
using NetWorth.DAL;

namespace NetWorth.App;

/// <summary>
/// The setup window: first run, unlock with the recovery key, or restore a backup. Closes itself
/// once <see cref="VaultViewModel.Session"/> is set.
/// </summary>
public partial class VaultWindow : Window
{
    // For the XAML loader. The app always passes a vault, which sets the data context.
    public VaultWindow() => InitializeComponent();

    public VaultWindow(Vault vault, Texts texts, VaultMode mode, string? backupPath = null, Action? beforeReplace = null, string? initialError = null) : this()
    {
        var model = new VaultViewModel(vault, texts, mode, backupPath, beforeReplace, initialError);
        DataContext = model;
        model.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(VaultViewModel.Session) && model.Session is not null)
                Close();
        };
    }

    private VaultViewModel Model => (VaultViewModel)DataContext!;

    public VaultSession? Session => Model.Session;

    private void CreateClick(object? sender, RoutedEventArgs e) => Model.Create();

    private void ContinueClick(object? sender, RoutedEventArgs e) => Model.Continue();

    private void UnlockClick(object? sender, RoutedEventArgs e) => Model.Unlock();

    private void RestoreClick(object? sender, RoutedEventArgs e) => Model.Restore();

    private void CancelClick(object? sender, RoutedEventArgs e)
    {
        if (Model.Cancel())
        {
            Close();
        }
    }

    private async void RestoreBackupClick(object? sender, RoutedEventArgs e)
    {
        var path = await Pickers.BackupFile(this, Model.Texts.RestoreBackup, Model.Texts.BackupFileFilter);
        if (path is not null)
            Model.UseBackup(path);
    }
}

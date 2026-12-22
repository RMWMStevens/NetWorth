using Avalonia.Controls;
using Avalonia.Interactivity;
using NetWorth.DAL;
using NetWorth.Lib;

namespace NetWorth.App;

public partial class MainWindow : Window
{
    private readonly Vault? _vault;
    private AppDbContext? _session;

    // Without a vault, as the tests build the window: the data menu stays disabled.
    public MainWindow()
    {
        InitializeComponent();
        MakeBackupItem.IsEnabled = false;
        RestoreBackupItem.IsEnabled = false;
    }

    internal MainWindow(AppDbContext session, Vault vault, Language language) : this()
    {
        _session = session;
        _vault = vault;
        DataContext = new MainViewModel(language, LanguageFile.Write);
        MakeBackupItem.IsEnabled = true;
        RestoreBackupItem.IsEnabled = true;
        // Recent changes stay in the database file only once the session is disposed.
        Closed += (_, _) => _session?.Dispose();
    }

    private Texts Texts => ((MainViewModel)DataContext!).Texts;

    private async void MakeBackupClick(object? sender, RoutedEventArgs e)
    {
        if (_vault is null)
            return;

        var folder = await Pickers.Folder(this, Texts.MakeBackup);
        if (folder is null)
            return;

        try
        {
            var path = _vault.Backup(folder);
            await new MessageWindow(Texts, $"{Texts.BackupDone}\n{path}").ShowDialog(this);
        }
        catch (Exception error)
        {
            await new MessageWindow(Texts, ErrorText.For(Texts, error)).ShowDialog(this);
        }
    }

    private async void RestoreBackupClick(object? sender, RoutedEventArgs e)
    {
        if (_vault is null)
            return;

        var path = await Pickers.BackupFile(this, Texts.RestoreBackup, Texts.BackupFileFilter);
        if (path is null)
            return;

        // The session is closed only once the backup copy is proven good, inside the restore.
        var window = new VaultWindow(_vault, Texts, VaultMode.Restore, path, () =>
        {
            _session?.Dispose();
            _session = null;
        });
        await window.ShowDialog(this);

        if (window.Session is { } opened)
        {
            _session = opened;
            await new MessageWindow(Texts, Texts.RestoredDone).ShowDialog(this);
        }
        else if (_session is null)
        {
            // The restore did not finish; the old set was put back. Open it again.
            try
            {
                _session = _vault.OpenWithWindowsKey();
            }
            catch (Exception error)
            {
                await new MessageWindow(Texts, ErrorText.For(Texts, error)).ShowDialog(this);
            }
        }
    }
}

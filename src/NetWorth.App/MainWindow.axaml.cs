using System.Globalization;
using Avalonia.Controls;
using Avalonia.Interactivity;
using NetWorth.DAL;
using NetWorth.Lib;

namespace NetWorth.App;

public partial class MainWindow : Window
{
    private readonly Vault? _vault;
    private VaultSession? _session;
    private FiltersViewModel? _filters;
    private OverviewViewModel? _overview;
    private SpendingViewModel? _spending;
    private FixedCostsViewModel? _fixedCosts;
    private ImportViewModel? _import;
    private HouseholdViewModel? _household;
    private TransactionsViewModel? _transactions;
    private ValuesViewModel? _values;
    private SharedAccountViewModel? _shared;
    private bool _wired;

    // The height of the top bar with the filters on one row.
    private const double BarHeight = 87;

    // Without a vault, as the tests build the window: backup and restore stay disabled.
    public MainWindow()
    {
        InitializeComponent();
        HouseholdView.MakeBackupButton.IsEnabled = false;
        HouseholdView.RestoreBackupButton.IsEnabled = false;
        HouseholdView.MakeBackupButton.Click += MakeBackupClick;
        HouseholdView.RestoreBackupButton.Click += RestoreBackupClick;
        DataContextChanged += (_, _) => WireScreens();
        PageScroll.LayoutUpdated += (_, _) => FitPage();
    }

    // A ScrollViewer measures its content with unbounded height, and the screens' lists need a
    // bounded one. So the page gets an explicit height: the window's, or what the open screen needs
    // when that is more. Only a screen with a MinHeight needs more.
    private void FitPage()
    {
        var needed = TransactionsView.IsVisible
            ? ScreenHost.Margin.Top + ScreenHost.Margin.Bottom + TransactionsView.MinHeight
            : 0;
        var height = Math.Max(PageScroll.Bounds.Height, needed);
        if (Page.Height != height)
        {
            Page.Height = height;
        }
    }

    // The save action is a parameter so a test can pass a no-op and leave the real setting alone.
    internal MainWindow(VaultSession session, Vault vault, Language language, Action<Language> save) : this()
    {
        _session = session;
        _vault = vault;
        var main = new MainViewModel(language, save);
        ReadSettings(main);
        DataContext = main;
        HouseholdView.MakeBackupButton.IsEnabled = true;
        HouseholdView.RestoreBackupButton.IsEnabled = true;
        // Dispose releases the lock on the database file.
        Closed += (_, _) => _session?.Dispose();
    }

    private Texts Texts => ((MainViewModel)DataContext!).Texts;

    // The names and Hide amounts live in the database, so they are read for each session before a
    // screen draws. On a damaged data page the window keeps the usual words and hides the amounts,
    // as the switch may be on; the Household screen reads the names too and shows the error.
    private void ReadSettings(MainViewModel main)
    {
        string? me = null;
        string? partner = null;
        bool hidden;
        try
        {
            me = _session?.FindMetaValue(SettingKeys.MyName)?.Value;
            partner = _session?.FindMetaValue(SettingKeys.PartnerName)?.Value;
            hidden = _session?.FindMetaValue(SettingKeys.HideAmounts) is not null;
        }
        catch (Exception)
        {
            hidden = true;
        }

        main.UseNames(me, partner);
        main.UseHiddenAmounts(hidden);
    }

    private async void HideAmountsClick(object? sender, RoutedEventArgs e)
    {
        var main = (MainViewModel)DataContext!;
        var hidden = !AmountText.Hidden;
        main.UseHiddenAmounts(hidden);
        // Only the open screen is read again; the others are read when they open. Household shows
        // no amounts, and reading it again would drop values typed but not saved.
        var screen = main.Selected.Screen;
        if (screen == Screen.Transactions && _transactions is not null)
        {
            _transactions.KeepPick(() => ShowScreen(screen));
        }
        else if (screen != Screen.Household)
        {
            ShowScreen(screen);
        }
        try
        {
            _session?.SetMetaValue(SettingKeys.HideAmounts, hidden ? "true" : null);
        }
        catch (Exception error)
        {
            await new MessageWindow(Texts, ErrorText.For(Texts, error), isError: true).ShowDialog(this);
        }
    }

    // The screens get the session through a provider, so a restore that replaces the session
    // reaches them too. The language switch reaches them through RefreshTexts.
    private void WireScreens()
    {
        if (_wired || DataContext is not MainViewModel main)
        {
            return;
        }

        _wired = true;
        _filters = new FiltersViewModel(() => _session, () => main.Texts);
        _overview = new OverviewViewModel(() => _session, () => main.Texts, _filters);
        _spending = new SpendingViewModel(() => _session, () => main.Texts, _filters);
        _fixedCosts = new FixedCostsViewModel(() => _session, () => main.Texts, _filters);
        _import = new ImportViewModel(() => _session, () => main.Texts);
        _import.ShowOverviewRequested += () => main.Selected = main.Screens.Single(item => item.Screen == Screen.Overview);
        _import.FillIbanRequested += id =>
        {
            main.Selected = main.Screens.Single(item => item.Screen == Screen.Household);
            _household!.Selected = _household.Accounts.FirstOrDefault(row => row.Id == id);
        };
        _household = new HouseholdViewModel(() => _session, () => main.Texts);
        _household.NamesChanged += (me, partner) => main.UseNames(me, partner);
        _transactions = new TransactionsViewModel(() => _session, () => main.Texts, _filters);
        _values = new ValuesViewModel(() => _session, () => main.Texts, _filters);
        _shared = new SharedAccountViewModel(() => _session, () => main.Texts, _filters);
        FiltersView.DataContext = _filters;
        SharedAccountView.DataContext = _shared;
        ValuesView.DataContext = _values;
        OverviewView.DataContext = _overview;
        SpendingView.DataContext = _spending;
        FixedCostsView.DataContext = _fixedCosts;
        ImportView.DataContext = _import;
        HouseholdView.DataContext = _household;
        TransactionsView.DataContext = _transactions;
        // The two screens that read the waiting payments keep the badge in the menu up to date.
        _overview.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(OverviewViewModel.WaitingCount))
            {
                main.ShowWaiting(_overview.WaitingCount);
            }
        };
        _transactions.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(TransactionsViewModel.WaitingCount))
            {
                main.ShowWaiting(_transactions.WaitingCount);
            }
        };
        main.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(MainViewModel.Selected))
            {
                ShowScreen(main.Selected.Screen);
            }
            else if (args.PropertyName == nameof(MainViewModel.Texts))
            {
                _filters.RefreshTexts();
                _overview.RefreshTexts();
                _spending.RefreshTexts();
                _fixedCosts.RefreshTexts();
                _import.RefreshTexts();
                _household.RefreshTexts();
                _transactions.RefreshTexts();
                _values.RefreshTexts();
                _shared.RefreshTexts();
            }
        };
        ShowScreen(main.Selected.Screen);
    }

    private void ShowScreen(Screen screen)
    {
        var overview = screen == Screen.Overview;
        var spending = screen == Screen.Spending;
        var fixedCosts = screen == Screen.FixedCosts;
        var transactions = screen == Screen.Transactions;
        var values = screen == Screen.Values;
        var shared = screen == Screen.SharedAccount;
        SharedAccountView.IsVisible = shared;
        FixedCostsView.IsVisible = fixedCosts;
        ValuesView.IsVisible = values;
        OverviewView.IsVisible = overview;
        SpendingView.IsVisible = spending;
        ImportView.IsVisible = screen == Screen.Import;
        HouseholdView.IsVisible = screen == Screen.Household;
        TransactionsView.IsVisible = transactions;
        // The filter bar shows only on a screen that uses the filters.
        var filtered = overview || spending || fixedCosts || transactions || values || shared;
        // In a narrow window the filters take two rows. Without them the bar keeps that height.
        if (filtered)
        {
            TopBar.MinHeight = BarHeight;
        }
        else if (FiltersView.IsVisible)
        {
            TopBar.MinHeight = Math.Max(BarHeight, TopBar.Bounds.Height);
        }

        FiltersView.IsVisible = filtered;
        // The split shows both people's parts in full, so "joint accounts count for half" would be wrong there.
        if (_filters is not null)
        {
            _filters.HidesJointNote = shared;
        }

        // A filter pick refreshes only the visible screen; this method refreshes a screen when it
        // opens, so a hidden screen reads nothing.
        if (_overview is not null)
        {
            _overview.IsShown = overview;
        }

        if (_spending is not null)
        {
            _spending.IsShown = spending;
        }

        if (_fixedCosts is not null)
        {
            _fixedCosts.IsShown = fixedCosts;
        }

        if (_transactions is not null)
        {
            _transactions.IsShown = transactions;
        }

        if (_values is not null)
        {
            _values.IsShown = values;
        }

        if (_shared is not null)
        {
            _shared.IsShown = shared;
        }

        if (filtered)
        {
            _filters?.Refresh();
        }

        if (overview)
        {
            _overview?.Refresh();
        }

        if (spending)
        {
            _spending?.Refresh();
        }

        if (fixedCosts)
        {
            _fixedCosts?.Refresh();
        }

        if (transactions)
        {
            _transactions?.Refresh();
        }

        if (values)
        {
            _values?.Refresh();
        }

        if (shared)
        {
            _shared?.Refresh();
        }

        if (screen == Screen.Household)
        {
            _household?.Refresh();
        }
    }

    private async void MakeBackupClick(object? sender, RoutedEventArgs e)
    {
        if (_vault is null)
            return;

        var folder = await Pickers.Folder(this, Texts.MakeBackup);
        if (folder is null)
            return;

        string message;
        bool isError;
        try
        {
            var (path, dateError) = BackUp(_vault, folder);
            (message, isError) = BackupMessage(path, dateError);
        }
        catch (Exception error)
        {
            message = ErrorText.For(Texts, error);
            isError = true;
        }

        _household?.ReadLastBackup();
        await new MessageWindow(Texts, message, isError).ShowDialog(this);
    }

    // The message the backup ends with, and whether it shows in red. Internal so a test can check
    // the decision without the folder picker and the dialog.
    internal (string Message, bool IsError) BackupMessage(string path, Exception? dateError)
    {
        var message = $"{Texts.BackupDone}\n{path}";
        if (dateError is null)
            return (message, false);

        // The date not saving is an error too, so the message shows in red.
        return ($"{message}\n{Texts.BackupDateNotSaved}\n{ErrorText.For(Texts, dateError)}", true);
    }

    // The date is saved before the copy is made, so a restored backup shows its own date. A database
    // that cannot save the date still gets its backup, and a failed backup puts the old date back.
    // Internal so a headless test can run it without the folder picker.
    internal (string Path, Exception? DateError) BackUp(Vault vault, string folder)
    {
        string? previous = null;
        var saved = false;
        Exception? dateError = null;
        try
        {
            previous = _session?.FindMetaValue(SettingKeys.LastBackup)?.Value;
            _session?.SetMetaValue(SettingKeys.LastBackup, DateOnly.FromDateTime(DateTime.Now).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            saved = true;
        }
        catch (Exception error)
        {
            dateError = error;
        }

        try
        {
            return (vault.Backup(folder), dateError);
        }
        catch (Exception) when (saved)
        {
            try
            {
                _session?.SetMetaValue(SettingKeys.LastBackup, previous);
            }
            catch (Exception)
            {
                // The backup's own error is the one to show.
            }

            throw;
        }
    }

    // The screens held rows of the old database; read them again from the restored one, so Save
    // does not run by an old Id and a picked preview does not keep its old IsNew. The Transactions
    // screen drops its selection first: the same Id can be a different payment in the restored
    // database. Internal so a headless test can drive a restore over an open window without the
    // file picker.
    internal void UseRestoredSession(VaultSession opened)
    {
        _session = opened;
        if (DataContext is MainViewModel main)
        {
            ReadSettings(main);
        }

        _filters?.Refresh();
        _overview?.Refresh();
        _spending?.Refresh();
        _fixedCosts?.Refresh();
        _household?.Refresh();
        _shared?.Refresh();
        _import?.Clear();
        if (_values is not null)
        {
            _values.Selected = null;
            _values.Refresh();
        }

        if (_transactions is not null)
        {
            _transactions.Selected = null;
            _transactions.Refresh();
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
            UseRestoredSession(opened);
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
                await new MessageWindow(Texts, ErrorText.For(Texts, error), isError: true).ShowDialog(this);
            }
        }
    }
}

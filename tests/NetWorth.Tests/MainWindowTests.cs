using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using NetWorth.App;
using NetWorth.DAL;
using NetWorth.Lib;

namespace NetWorth.Tests;

public class MainWindowTests
{
    [AvaloniaFact]
    public void Window_WhenShown_HasTheAppIcon()
    {
        var window = Show(Language.English);

        Assert.NotNull(window.Icon);
    }

    [AvaloniaFact]
    public void LanguageSwitch_ToDutch_ChangesEveryTextWithoutRestartAndSavesIt()
    {
        var saved = new List<Language>();
        var window = Show(Language.English, saved.Add);
        Assert.Contains("Overview", TextsOf(window));

        window.FindControl<ComboBox>("LanguageBox")!.SelectedIndex = (int)Language.Dutch;
        Dispatcher.UIThread.RunJobs();

        var texts = TextsOf(window);
        foreach (var expected in new[] { "Overzicht", "Uitgaven", "Vaste lasten", "Transacties", "Importeren", "Gezamenlijk", "Waarden, 1 januari", "Huishouden", "Taal" })
        {
            Assert.Contains(expected, texts);
        }

        Assert.DoesNotContain("Overview", texts);
        Assert.Equal([Language.Dutch], saved);
        Assert.Equal("nl-NL", CultureInfo.CurrentCulture.Name);
        Assert.Equal("nl-NL", CultureInfo.CurrentUICulture.Name);
    }

    [AvaloniaFact]
    public void Navigation_OpenScreen_ShowsABarAndNotOnlyAColour()
    {
        var window = Show(Language.English);
        var navigation = window.FindControl<ListBox>("Navigation")!;

        var (open, other) = (BarOf(navigation, 0), BarOf(navigation, 1));

        Assert.Equal(3, open.BorderThickness.Left);
        Assert.Equal(Color.Parse("#74c9dc"), ((ISolidColorBrush)open.BorderBrush!).Color);
        Assert.Equal(Colors.Transparent, ((ISolidColorBrush)other.BorderBrush!).Color);
    }

    [AvaloniaFact]
    public void Navigation_ArrowKey_OpensTheNextScreen()
    {
        var window = Show(Language.English);
        var navigation = window.FindControl<ListBox>("Navigation")!;
        navigation.ContainerFromIndex(0)!.Focus(NavigationMethod.Tab);

        window.KeyPressQwerty(PhysicalKey.ArrowDown, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal("Spending", window.FindControl<TextBlock>("Heading")!.Text);
    }

    [AvaloniaFact]
    public void Controls_AtTheSmallestWindow_AreAtLeast44PixelsHigh()
    {
        var window = Show(Language.Dutch);
        window.Width = window.MinWidth;
        window.Height = window.MinHeight;
        Dispatcher.UIThread.RunJobs();

        var items = window.GetVisualDescendants().OfType<ListBoxItem>().ToList();

        Assert.NotEmpty(items);
        Assert.All(items, item => Assert.True(item.Bounds.Height >= 44, $"{item} is {item.Bounds.Height} high"));
        Assert.True(window.FindControl<ComboBox>("LanguageBox")!.Bounds.Height >= 44);
    }

    [AvaloniaFact]
    public void LanguageBox_WithKeyboardFocus_HasReadableText()
    {
        var box = Show(Language.English).FindControl<ComboBox>("LanguageBox")!;

        box.Focus(NavigationMethod.Tab);
        Dispatcher.UIThread.RunJobs();

        var layers = box.GetVisualDescendants().OfType<Border>().ToList();
        var background = Over(layers.Single(layer => layer.Name == "Background").Background, Colors.Black);
        var highlight = layers.Single(layer => layer.Name == "HighlightBackground");
        Assert.True(highlight.IsVisible);
        AssertReadable(box.GetVisualDescendants().OfType<TextBlock>().Single(text => text.Text == "English"), Over(highlight.Background, background));
    }

    [AvaloniaTheory]
    [InlineData(null)]
    [InlineData(":pointerover")]
    [InlineData(":pressed")]
    public void LanguageList_Items_AreReadableAndAtLeast44PixelsHigh(string? state)
    {
        var box = Show(Language.English).FindControl<ComboBox>("LanguageBox")!;
        box.IsDropDownOpen = true;
        Dispatcher.UIThread.RunJobs();

        foreach (var index in new[] { 0, 1 })
        {
            var item = (ComboBoxItem)box.ContainerFromIndex(index)!;
            if (state is not null)
            {
                ((IPseudoClasses)item.Classes).Set(state, true);
                Dispatcher.UIThread.RunJobs();
            }

            var presenter = item.GetVisualDescendants().OfType<ContentPresenter>().First(part => part.Name == "PART_ContentPresenter");
            var popup = item.GetVisualAncestors().OfType<Border>().First(border => border.Background is ISolidColorBrush { Color.A: 255 });

            Assert.True(item.Bounds.Height >= 44, $"Item {index} is {item.Bounds.Height} high");
            Assert.Equal(3, presenter.BorderThickness.Left);
            AssertReadable(item.GetVisualDescendants().OfType<TextBlock>().Single(), Over(presenter.Background, Over(popup.Background, Colors.Black)));
        }
    }

    [AvaloniaFact]
    public void DataMenu_AndItsItems_AreAtLeast44PixelsHighAndReadable()
    {
        // A vault-backed window: without one the menu items are disabled, and disabled text is
        // drawn in the theme's disabled colour, which WCAG exempts.
        using var temp = new TempFolder();
        var vault = new Vault(temp.PathTo("data"), new FakeKeyProtector());
        vault.Create(RecoveryKey.Generate());
        using var session = vault.OpenWithWindowsKey();
        var window = new MainWindow(session, vault, Language.English, _ => { });
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var data = window.GetVisualDescendants().OfType<MenuItem>().Single(item => Equals(item.Header, "Data"));
        Assert.True(data.Bounds.Height >= 44, $"Data is {data.Bounds.Height} high");
        var header = TextOf(data);
        AssertReadable(header, DrawnBehind(header));

        data.IsSubMenuOpen = true;
        Dispatcher.UIThread.RunJobs();

        var items = Enumerable.Range(0, data.ItemCount).Select(data.ContainerFromIndex).OfType<MenuItem>().ToList();
        Assert.Equal(2, items.Count);
        foreach (var item in items)
        {
            Assert.True(item.Bounds.Height >= 44, $"'{item.Header}' is {item.Bounds.Height} high");
            var text = TextOf(item);
            AssertReadable(text, DrawnBehind(text));
        }

        data.IsSubMenuOpen = false;
        window.Close();
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void Start_WithADamagedDataPage_OpensTheWindowWithTheErrorAndTheDataMenu()
    {
        using var temp = new TempFolder();
        var vault = new Vault(temp.PathTo("data"), new FakeKeyProtector());
        vault.Create(RecoveryKey.Generate());
        var session = vault.OpenWithWindowsKey();
        var csv = temp.PathTo("rabobank.csv");
        File.Copy(TestFiles.PathOf("rabobank.csv"), csv);
        new BankImporter().ImportFile(session, csv, new Dictionary<AccountKey, NewAccountChoice>());

        // The database opens, but every read of the accounts fails, like a damaged data page.
        var opened = DamagedDatabase.ReopenWithTableDamaged(vault, session, temp.PathTo("data/networth.db"), "Accounts");
        var window = new MainWindow(opened, vault, Language.English, _ => { });
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();

            Assert.True(window.IsVisible);
            Assert.True(window.FindControl<MenuItem>("RestoreBackupItem")!.IsEnabled);
            var drawn = window.GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text).ToList();
            Assert.Contains(drawn, text => text is not null && text.StartsWith("NetWorth cannot do that.", StringComparison.Ordinal));
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    [AvaloniaFact]
    public void Closed_WithASession_DisposesItSoTheDatabaseFileIsFree()
    {
        using var temp = new TempFolder();
        var vault = new Vault(temp.PathTo("data"), new FakeKeyProtector());
        vault.Create(RecoveryKey.Generate());
        var session = vault.OpenWithWindowsKey();
        var window = new MainWindow(session, vault, Language.English, _ => { });
        window.Show();
        Dispatcher.UIThread.RunJobs();

        window.Close();
        Dispatcher.UIThread.RunJobs();

        // An undisposed session keeps the file open and blocks this delete on Windows.
        File.Delete(temp.PathTo("data/networth.db"));
    }

    [AvaloniaFact]
    public void Restore_OverAnOpenWindow_ShowsTheRestoredAccountsAndClearsTheImportPick()
    {
        using var temp = new TempFolder();
        var vault = new Vault(temp.PathTo("data"), new FakeKeyProtector());
        var recoveryKey = RecoveryKey.Generate();
        vault.Create(recoveryKey);
        var session = vault.OpenWithWindowsKey();
        var first = temp.PathTo("rabobank.csv");
        File.Copy(TestFiles.PathOf("rabobank.csv"), first);
        new BankImporter().ImportFile(session, first, new Dictionary<AccountKey, NewAccountChoice>());
        var backup = vault.Backup(temp.PathTo("backups"));

        // The live database moves on after the backup: a second account joins. The two-accounts
        // file also holds other rows for the first account, so keep only its second-account rows.
        var second = temp.PathTo("rabobank-second-account.csv");
        temp.Write("rabobank-second-account.csv", string.Join("\n",
            File.ReadAllLines(TestFiles.PathOf("rabobank-two-accounts.csv"))
                .Where(line => line.StartsWith("\"IBAN/BBAN\"", StringComparison.Ordinal) || line.StartsWith("\"NL00TEST0000000002\"", StringComparison.Ordinal))));
        new BankImporter().ImportFile(session, second, new Dictionary<AccountKey, NewAccountChoice>());

        var window = new MainWindow(session, vault, Language.English, _ => { });
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var main = (MainViewModel)window.DataContext!;

        main.Selected = main.Screens.Single(item => item.Screen == Screen.Household);
        Dispatcher.UIThread.RunJobs();
        var household = (HouseholdViewModel)window.FindControl<HouseholdView>("HouseholdView")!.DataContext!;
        Assert.Equal(2, household.Accounts.Count);
        // The selection sits on the second account, whose Id does not exist in the restored database.
        household.Selected = household.Accounts.Single(row => row.Account.Iban == "NL00TEST0000000002");

        main.Selected = main.Screens.Single(item => item.Screen == Screen.Import);
        Dispatcher.UIThread.RunJobs();
        var import = (ImportViewModel)window.FindControl<ImportView>("ImportView")!.DataContext!;
        import.UseFiles([first]);
        Assert.True(import.CanImport);

        // The restore itself, as the Data menu runs it: the old session closes once the backup copy
        // is proven good, the backup replaces the database, and a new session opens on it.
        vault.Restore(backup, recoveryKey, () => session.Dispose());
        window.UseRestoredSession(vault.OpenWithWindowsKey());
        Dispatcher.UIThread.RunJobs();

        var restored = Assert.Single(household.Accounts);
        Assert.Equal("NL00TEST0000000001", restored.Account.Iban);
        Assert.Equal("NL00TEST0000000001", household.Selected!.Account.Iban);
        Assert.Empty(import.FileNames);
        Assert.Empty(import.Accounts);
        Assert.False(import.CanImport);

        main.Selected = main.Screens.Single(item => item.Screen == Screen.Household);
        Dispatcher.UIThread.RunJobs();
        var drawn = window.FindControl<HouseholdView>("HouseholdView")!.GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text).ToList();
        Assert.Contains(drawn, text => text is not null && text.Contains("NL00TEST0000000001", StringComparison.Ordinal));
        Assert.DoesNotContain(drawn, text => text is not null && text.Contains("NL00TEST0000000002", StringComparison.Ordinal));

        window.Close();
        Dispatcher.UIThread.RunJobs();
    }

    private static void AssertReadable(TextBlock text, Color background)
    {
        var ratio = ColorTests.Ratio(Over(text.Foreground, background), background);
        Assert.True(ratio >= 4.5, $"'{text.Text}' on {background} is {ratio:0.00}:1");
    }

    // The header text, not the input-gesture text the theme's template also holds.
    private static TextBlock TextOf(MenuItem item) =>
        item.GetVisualDescendants().OfType<TextBlock>().Single(text => Equals(text.Text, item.Header as string));

    // The colour drawn behind a text: the backgrounds of its ancestors, composited from the top of
    // its tree down. A popup hangs outside the window tree, so black is the base there; an opaque
    // background covers it.
    private static Color DrawnBehind(Visual text)
    {
        var color = Colors.Black;
        foreach (var ancestor in text.GetVisualAncestors().Reverse())
        {
            color = BackgroundOf(ancestor) is { } brush ? Over(brush, color) : color;
        }

        return color;
    }

    private static IBrush? BackgroundOf(Visual visual) => visual switch
    {
        Border border => border.Background,
        Panel panel => panel.Background,
        ContentPresenter presenter => presenter.Background,
        TemplatedControl control => control.Background,
        _ => null,
    };

    // The colour that shows when a brush, maybe see-through, is drawn over another colour.
    private static Color Over(IBrush? brush, Color below)
    {
        if (brush is not ISolidColorBrush solid)
        {
            return below;
        }

        var alpha = solid.Color.A / 255.0 * solid.Opacity;
        byte Mix(byte top, byte bottom) => (byte)Math.Round((top * alpha) + (bottom * (1 - alpha)));
        return Color.FromRgb(Mix(solid.Color.R, below.R), Mix(solid.Color.G, below.G), Mix(solid.Color.B, below.B));
    }

    private static MainWindow Show(Language language, Action<Language>? save = null)
    {
        var window = new MainWindow { DataContext = new MainViewModel(language, save ?? (_ => { })) };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    // What is drawn, not what the list item asks for: the theme decides which of the two shows.
    private static ContentPresenter BarOf(ListBox list, int index) =>
        list.ContainerFromIndex(index)!.GetVisualDescendants().OfType<ContentPresenter>().First(presenter => presenter.Name == "PART_ContentPresenter");

    [AvaloniaFact]
    public void TransactionsScreen_Open_ShowsTheRowsAndTheCategoryFilter()
    {
        using var temp = new TempFolder();
        var vault = new Vault(temp.PathTo("data"), new FakeKeyProtector());
        vault.Create(RecoveryKey.Generate());
        using var session = vault.OpenWithWindowsKey();
        var csv = temp.PathTo("rabobank.csv");
        File.Copy(TestFiles.PathOf("rabobank.csv"), csv);
        new BankImporter().ImportFile(session, csv, new Dictionary<AccountKey, NewAccountChoice>());
        var window = new MainWindow(session, vault, Language.English, _ => { });
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var main = (MainViewModel)window.DataContext!;

        main.Selected = main.Screens.Single(item => item.Screen == Screen.Transactions);
        Dispatcher.UIThread.RunJobs();

        Assert.True(window.FindControl<TransactionsView>("TransactionsView")!.IsVisible);
        Assert.True(window.FindControl<FiltersView>("FiltersView")!.IsVisible);
        var drawn = window.FindControl<TransactionsView>("TransactionsView")!.GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text).ToList();
        Assert.Contains("Supermarkt Voorbeeld", drawn);

        // A screen without filters hides the filter bar again.
        main.Selected = main.Screens.Single(item => item.Screen == Screen.Household);
        Dispatcher.UIThread.RunJobs();
        Assert.False(window.FindControl<FiltersView>("FiltersView")!.IsVisible);

        window.Close();
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void TransactionsScreen_WithAServicePayee_ShowsTheKeywordBox()
    {
        using var temp = new TempFolder();
        var vault = new Vault(temp.PathTo("data"), new FakeKeyProtector());
        vault.Create(RecoveryKey.Generate());
        using var session = vault.OpenWithWindowsKey();
        // The shop rows name only the payment service, so a rule for them keys on the description.
        var csv = temp.PathTo("rabobank-service-payee.csv");
        var lines = File.ReadAllLines(TestFiles.PathOf("rabobank-two-accounts.csv"));
        File.WriteAllLines(csv, lines.Select(line => line.Contains("\"NL00TEST0000000005\"", StringComparison.Ordinal)
            ? line.Replace("\"Winkel Voorbeeld\"", "\"Stichting Mollie Payments\"", StringComparison.Ordinal)
            : line));
        new BankImporter().ImportFile(session, csv, new Dictionary<AccountKey, NewAccountChoice>());
        var window = new MainWindow(session, vault, Language.English, _ => { });
        try
        {
            window.Show();
            window.Width = 1920;
            window.Height = 1080;
            Dispatcher.UIThread.RunJobs();
            var main = (MainViewModel)window.DataContext!;
            main.Selected = main.Screens.Single(item => item.Screen == Screen.Transactions);
            Dispatcher.UIThread.RunJobs();

            var view = window.FindControl<TransactionsView>("TransactionsView")!;
            var model = (TransactionsViewModel)view.DataContext!;
            model.Selected = model.Rows.First(row => row.Payee == "Stichting Mollie Payments" && row.Account == "NL00TEST0000000001");
            model.CategoryIndex = model.PickerNames.ToList().IndexOf(model.Texts.CategoryGroceries);
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();

            var box = view.GetVisualDescendants().OfType<TextBox>().First(control => control.Name == "KeywordBox");
            Assert.True(box.IsVisible);
            Assert.True(box.Bounds.Height >= 44, $"the keyword box is {box.Bounds.Height} high");
            Assert.Equal(model.Texts.KeywordLabel, AutomationProperties.GetName(box));
            Assert.Equal("Eerste rekening drie", model.KeywordText);
            var always = view.GetVisualDescendants().OfType<Button>().First(control => control.Name == "AlwaysButton");
            Assert.Equal(model.Texts.AlwaysForWords, always.Content);
            Assert.True(always.IsEnabled);

            // Typing goes on in the box: the panel around it does not take the focus away.
            box.Focus();
            box.SelectAll();
            foreach (var letter in new[] { "r", "e", "k" })
            {
                window.KeyTextInput(letter);
                Dispatcher.UIThread.RunJobs();
            }

            Assert.Equal("rek", model.KeywordText);
            Assert.True(box.IsFocused);
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    [AvaloniaFact]
    public void TransactionsScreen_InDutch_ShowsItsOwnWords()
    {
        using var temp = new TempFolder();
        var vault = new Vault(temp.PathTo("data"), new FakeKeyProtector());
        vault.Create(RecoveryKey.Generate());
        using var session = vault.OpenWithWindowsKey();
        var csv = temp.PathTo("rabobank.csv");
        File.Copy(TestFiles.PathOf("rabobank.csv"), csv);
        new BankImporter().ImportFile(session, csv, new Dictionary<AccountKey, NewAccountChoice>());
        var window = new MainWindow(session, vault, Language.English, _ => { });
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var main = (MainViewModel)window.DataContext!;
        main.Selected = main.Screens.Single(item => item.Screen == Screen.Transactions);
        Dispatcher.UIThread.RunJobs();

        // A picked payment and category stay through the switch, also with the real list box, which
        // drops its selection when its list is replaced.
        var model = (TransactionsViewModel)window.FindControl<TransactionsView>("TransactionsView")!.DataContext!;
        model.Selected = model.Rows.First(row => row.Payee == "Supermarkt Voorbeeld");
        model.CategoryIndex = 1;
        Dispatcher.UIThread.RunJobs();
        var picked = model.Selected.Id;

        window.FindControl<ComboBox>("LanguageBox")!.SelectedIndex = (int)Language.Dutch;
        Dispatcher.UIThread.RunJobs();

        var drawn = TextsOf(window);
        Assert.Contains("Transacties", drawn);
        Assert.Contains("Categorie", drawn);
        Assert.Contains("Supermarkt Voorbeeld", drawn);
        Assert.Equal(picked, model.Selected?.Id);
        Assert.Equal(1, model.CategoryIndex);
        var list = window.FindControl<TransactionsView>("TransactionsView")!.FindControl<ListBox>("PaymentList")!;
        Assert.Same(model.Selected, list.SelectedItem);

        window.Close();
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void TransactionsScreen_SearchThatKeepsThePickedPayment_KeepsTheSelectionAndTheNote()
    {
        using var temp = new TempFolder();
        var vault = new Vault(temp.PathTo("data"), new FakeKeyProtector());
        vault.Create(RecoveryKey.Generate());
        using var session = vault.OpenWithWindowsKey();
        var csv = temp.PathTo("rabobank.csv");
        File.Copy(TestFiles.PathOf("rabobank.csv"), csv);
        new BankImporter().ImportFile(session, csv, new Dictionary<AccountKey, NewAccountChoice>());
        var window = new MainWindow(session, vault, Language.English, _ => { });
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var main = (MainViewModel)window.DataContext!;
            main.Selected = main.Screens.Single(item => item.Screen == Screen.Transactions);
            Dispatcher.UIThread.RunJobs();
            var view = window.FindControl<TransactionsView>("TransactionsView")!;
            var model = (TransactionsViewModel)view.DataContext!;
            var list = view.FindControl<ListBox>("PaymentList")!;
            model.Selected = model.Rows.First(row => row.Payee == "Supermarkt Voorbeeld");
            model.CategoryIndex = 1;
            model.ApplyOnlyThisOne();
            Dispatcher.UIThread.RunJobs();
            var picked = model.Selected!.Id;
            Assert.True(model.HasNote);

            model.SearchText = "Supermarkt";
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(picked, model.Selected?.Id);
            Assert.Same(model.Selected, list.SelectedItem);
            Assert.True(model.HasNote);
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    [AvaloniaFact]
    public void TransactionsScreen_HeaderAndRows_LineUpTheirColumns()
    {
        using var temp = new TempFolder();
        var vault = new Vault(temp.PathTo("data"), new FakeKeyProtector());
        vault.Create(RecoveryKey.Generate());
        using var session = vault.OpenWithWindowsKey();
        var csv = temp.PathTo("rabobank.csv");
        File.Copy(TestFiles.PathOf("rabobank.csv"), csv);
        new BankImporter().ImportFile(session, csv, new Dictionary<AccountKey, NewAccountChoice>());
        var window = new MainWindow(session, vault, Language.English, _ => { });
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var main = (MainViewModel)window.DataContext!;
            main.Selected = main.Screens.Single(item => item.Screen == Screen.Transactions);
            Dispatcher.UIThread.RunJobs();

            var view = window.FindControl<TransactionsView>("TransactionsView")!;
            var list = view.FindControl<ListBox>("PaymentList")!;
            var header = view.GetVisualDescendants().OfType<Grid>()
                .First(g => g.ColumnDefinitions.Count == 6 && g.Children.OfType<TextBlock>().Any(t => t.Text == "Date"));
            var row = list.GetVisualDescendants().OfType<Grid>()
                .First(g => g.ColumnDefinitions.Count == 6 && g.Children.OfType<TextBlock>().Count() == 6);
            var headerCells = header.Children.OfType<TextBlock>().ToList();
            var rowCells = row.Children.OfType<TextBlock>().ToList();

            // The date columns start at the same x, the amount columns end at the same x.
            var headDate = headerCells[0].TranslatePoint(new Point(0, 0), view)!.Value.X;
            var rowDate = rowCells[0].TranslatePoint(new Point(0, 0), view)!.Value.X;
            Assert.Equal(headDate, rowDate);
            var headAmount = headerCells[5].TranslatePoint(new Point(headerCells[5].Bounds.Width, 0), view)!.Value.X;
            var rowAmount = rowCells[5].TranslatePoint(new Point(rowCells[5].Bounds.Width, 0), view)!.Value.X;
            Assert.Equal(headAmount, rowAmount);
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    [AvaloniaFact]
    public void TransactionsScreen_ScrolledToAWiderAmount_HeaderAndRowStillLineUp()
    {
        using var temp = new TempFolder();
        var vault = new Vault(temp.PathTo("data"), new FakeKeyProtector());
        vault.Create(RecoveryKey.Generate());
        using var session = vault.OpenWithWindowsKey();
        // 30 rows, so the list scrolls. The oldest row carries an amount far wider than the rest,
        // and it sits at the bottom of the list, off screen until the list scrolls to it.
        var lines = File.ReadAllLines(TestFiles.PathOf("rabobank.csv"));
        var rows = new List<string> { lines[0] };
        for (var i = 0; i < 30; i++)
        {
            var day = (i % 28) + 1;
            var month = (i / 28) + 1;
            var line = lines[2].Replace("\"2\",\"2026-01-05\"", $"\"{10 + i}\",\"2026-{month:00}-{day:00}\"", StringComparison.Ordinal);
            if (i == 0)
            {
                line = line.Replace("\"-42,17\"", "\"-1234567,89\"", StringComparison.Ordinal);
            }

            rows.Add(line);
        }

        var csv = temp.PathTo("rabobank-wide-amount.csv");
        File.WriteAllLines(csv, rows);
        new BankImporter().ImportFile(session, csv, new Dictionary<AccountKey, NewAccountChoice>());
        var window = new MainWindow(session, vault, Language.English, _ => { });
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var main = (MainViewModel)window.DataContext!;
            main.Selected = main.Screens.Single(item => item.Screen == Screen.Transactions);
            Dispatcher.UIThread.RunJobs();

            var view = window.FindControl<TransactionsView>("TransactionsView")!;
            var model = (TransactionsViewModel)view.DataContext!;
            var list = view.FindControl<ListBox>("PaymentList")!;
            var header = view.GetVisualDescendants().OfType<Grid>()
                .First(g => g.ColumnDefinitions.Count == 6 && g.Children.OfType<TextBlock>().Any(t => t.Text == "Date"));
            var headerCells = header.Children.OfType<TextBlock>().ToList();
            var amountWidthBefore = header.ColumnDefinitions[5].ActualWidth;

            // Scrolling realizes the wide row; the shared column sizes must follow it.
            var last = model.Rows.Count - 1;
            list.ScrollIntoView(last);
            Dispatcher.UIThread.RunJobs();
            Dispatcher.UIThread.RunJobs();

            var scroll = list.GetVisualDescendants().OfType<ScrollViewer>().First();
            Assert.True(scroll.Offset.Y > 0, "the list did not scroll to the wide row");
            var container = list.ContainerFromIndex(last);
            Assert.NotNull(container);
            var rowGrid = container!.GetVisualDescendants().OfType<Grid>()
                .First(g => g.ColumnDefinitions.Count == 6 && g.Children.OfType<TextBlock>().Count() == 6);
            var rowCells = rowGrid.Children.OfType<TextBlock>().ToList();

            // The amount column grew to the wide row's amount, in the header and the row alike.
            Assert.True(
                header.ColumnDefinitions[5].ActualWidth > amountWidthBefore,
                $"the amount column did not follow the scrolled row: {amountWidthBefore} before, {header.ColumnDefinitions[5].ActualWidth} after");
            Assert.Equal(header.ColumnDefinitions[5].ActualWidth, rowGrid.ColumnDefinitions[5].ActualWidth);

            // The date columns start at the same x, the amount columns end at the same x.
            var headDate = headerCells[0].TranslatePoint(new Point(0, 0), view)!.Value.X;
            var rowDate = rowCells[0].TranslatePoint(new Point(0, 0), view)!.Value.X;
            Assert.Equal(headDate, rowDate);
            var headAmount = headerCells[5].TranslatePoint(new Point(headerCells[5].Bounds.Width, 0), view)!.Value.X;
            var rowAmount = rowCells[5].TranslatePoint(new Point(rowCells[5].Bounds.Width, 0), view)!.Value.X;
            Assert.Equal(headAmount, rowAmount);
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    [AvaloniaFact]
    public void TransactionsScreen_Row_HasAReadableAutomationName()
    {
        using var temp = new TempFolder();
        var vault = new Vault(temp.PathTo("data"), new FakeKeyProtector());
        vault.Create(RecoveryKey.Generate());
        using var session = vault.OpenWithWindowsKey();
        var csv = temp.PathTo("rabobank.csv");
        File.Copy(TestFiles.PathOf("rabobank.csv"), csv);
        new BankImporter().ImportFile(session, csv, new Dictionary<AccountKey, NewAccountChoice>());
        var window = new MainWindow(session, vault, Language.English, _ => { });
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var main = (MainViewModel)window.DataContext!;
            main.Selected = main.Screens.Single(item => item.Screen == Screen.Transactions);
            Dispatcher.UIThread.RunJobs();

            var view = window.FindControl<TransactionsView>("TransactionsView")!;
            var model = (TransactionsViewModel)view.DataContext!;
            var list = view.FindControl<ListBox>("PaymentList")!;
            var item = (ListBoxItem)list.ContainerFromIndex(0)!;
            var row = model.Rows[0];

            // Not the record's ToString (a dump of every field), but date, payee, category, amount.
            Assert.Equal($"{row.Date}, {row.Payee}, {row.Category}, {row.Amount}", AutomationProperties.GetName(item));
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    [AvaloniaFact]
    public void TransactionsScreen_At900Px_StacksWithAScrollingListAndAReachablePanel()
    {
        using var temp = new TempFolder();
        var vault = new Vault(temp.PathTo("data"), new FakeKeyProtector());
        vault.Create(RecoveryKey.Generate());
        using var session = vault.OpenWithWindowsKey();
        // 30 rows, so the list must scroll at these heights. The Volgnr makes each row its own key.
        var lines = File.ReadAllLines(TestFiles.PathOf("rabobank.csv"));
        var rows = new List<string> { lines[0] };
        for (var i = 0; i < 30; i++)
        {
            var day = (i % 28) + 1;
            var month = (i / 28) + 1;
            rows.Add(lines[2].Replace("\"2\",\"2026-01-05\"", $"\"{10 + i}\",\"2026-{month:00}-{day:00}\"", StringComparison.Ordinal));
        }

        var csv = temp.PathTo("rabobank-many.csv");
        File.WriteAllLines(csv, rows);
        new BankImporter().ImportFile(session, csv, new Dictionary<AccountKey, NewAccountChoice>());
        var window = new MainWindow(session, vault, Language.English, _ => { });
        try
        {
            window.Show();
            window.Width = 900;
            Dispatcher.UIThread.RunJobs();
            var main = (MainViewModel)window.DataContext!;
            main.Selected = main.Screens.Single(item => item.Screen == Screen.Transactions);
            Dispatcher.UIThread.RunJobs();
            var view = window.FindControl<TransactionsView>("TransactionsView")!;
            var model = (TransactionsViewModel)view.DataContext!;
            model.Selected = model.Rows[0];

            // At 800 high and at the window's own Minimum: the list scrolls in a bounded height, and
            // the panel shows in full under it, reached with the page's scroll.
            foreach (var height in new[] { 800.0, window.MinHeight })
            {
                window.Height = height;
                Dispatcher.UIThread.RunJobs();
                Dispatcher.UIThread.RunJobs();

                var list = view.FindControl<ListBox>("PaymentList")!;
                var listScroll = list.GetVisualDescendants().OfType<ScrollViewer>().First();
                var panel = view.FindControl<Border>("CorrectionPanel")!;
                var panelScroll = panel.GetVisualDescendants().OfType<ScrollViewer>().First();

                Assert.True(
                    listScroll.Extent.Height > listScroll.Viewport.Height,
                    $"the list does not scroll at {height}: extent {listScroll.Extent.Height}, viewport {listScroll.Viewport.Height}");
                Assert.True(
                    panelScroll.Extent.Height <= panelScroll.Viewport.Height,
                    $"the panel is cut off at {height}: extent {panelScroll.Extent.Height}, viewport {panelScroll.Viewport.Height}");

                // The list stays inside its own row and does not draw over the panel.
                var listBottom = list.TranslatePoint(new Point(0, list.Bounds.Height), window)!.Value.Y;
                var panelTop = panel.TranslatePoint(new Point(0, 0), window)!.Value.Y;
                Assert.True(
                    listBottom <= panelTop,
                    $"the list draws over the panel at {height}: the list ends at {listBottom}, the panel starts at {panelTop}");

                // The save buttons are reachable: bringing the first one into view, as keyboard
                // focus does, scrolls the page to it.
                var save = view.FindControl<Button>("OnlyThisOneButton")!;
                save.BringIntoView();
                Dispatcher.UIThread.RunJobs();
                var saveTop = save.TranslatePoint(new Point(0, 0), window)!.Value.Y;
                Assert.True(
                    saveTop >= 0 && saveTop + save.Bounds.Height <= window.Bounds.Height,
                    $"the save button sits at {saveTop} in a window of {window.Bounds.Height} high");
                Assert.True(panel.Bounds.Width > 600, $"the stacked panel is {panel.Bounds.Width} wide");
            }
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    [AvaloniaTheory]
    [InlineData(640)]
    [InlineData(900)]
    [InlineData(1360)]
    public void TransactionsScreen_AtTheSmallestHeight_KeepsTheListUsableUnderTheHeading(double width)
    {
        using var temp = new TempFolder();
        var vault = new Vault(temp.PathTo("data"), new FakeKeyProtector());
        vault.Create(RecoveryKey.Generate());
        using var session = vault.OpenWithWindowsKey();
        var csv = temp.PathTo("rabobank.csv");
        File.Copy(TestFiles.PathOf("rabobank.csv"), csv);
        new BankImporter().ImportFile(session, csv, new Dictionary<AccountKey, NewAccountChoice>());
        var window = new MainWindow(session, vault, Language.English, _ => { });
        try
        {
            window.Show();
            window.Width = width;
            window.Height = window.MinHeight;
            Dispatcher.UIThread.RunJobs();
            var main = (MainViewModel)window.DataContext!;
            main.Selected = main.Screens.Single(item => item.Screen == Screen.Transactions);
            Dispatcher.UIThread.RunJobs();

            var view = window.FindControl<TransactionsView>("TransactionsView")!;
            var heading = window.FindControl<TextBlock>("Heading")!;
            var search = view.GetVisualDescendants().OfType<TextBox>().First();
            var list = view.FindControl<ListBox>("PaymentList")!;

            var searchTop = search.TranslatePoint(new Point(0, 0), window)!.Value.Y;
            var headingBottom = heading.TranslatePoint(new Point(0, heading.Bounds.Height), window)!.Value.Y;
            Assert.True(searchTop >= headingBottom, $"the search box starts at {searchTop}, the heading ends at {headingBottom}");

            // Room for two payments of 44 px.
            Assert.True(list.Bounds.Height >= 88, $"the list is {list.Bounds.Height} high");

            // Another screen gets the window's height back, without the page's own scroll.
            var page = window.FindControl<ScrollViewer>("PageScroll")!;
            Assert.True(page.Extent.Height > page.Viewport.Height, "the page does not scroll to the rest of the screen");
            main.Selected = main.Screens.Single(item => item.Screen == Screen.Overview);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(page.Viewport.Height, page.Extent.Height);
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    [AvaloniaFact]
    public void TransactionsScreen_SideBySideAfterATallerWindow_ShrinksThePageBack()
    {
        using var temp = new TempFolder();
        var vault = new Vault(temp.PathTo("data"), new FakeKeyProtector());
        vault.Create(RecoveryKey.Generate());
        using var session = vault.OpenWithWindowsKey();
        var csv = temp.PathTo("rabobank.csv");
        File.Copy(TestFiles.PathOf("rabobank.csv"), csv);
        new BankImporter().ImportFile(session, csv, new Dictionary<AccountKey, NewAccountChoice>());
        var window = new MainWindow(session, vault, Language.English, _ => { });
        try
        {
            window.Show();
            window.Width = 1400;
            window.Height = 800;
            Dispatcher.UIThread.RunJobs();
            var main = (MainViewModel)window.DataContext!;
            main.Selected = main.Screens.Single(item => item.Screen == Screen.Transactions);
            Dispatcher.UIThread.RunJobs();

            foreach (var height in new[] { 1300, 800 })
            {
                window.Height = height;
                Dispatcher.UIThread.RunJobs();
                Dispatcher.UIThread.RunJobs();
            }

            var page = window.FindControl<ScrollViewer>("PageScroll")!;
            Assert.Equal(page.Viewport.Height, page.Extent.Height);
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    private static List<string> TextsOf(Window window) =>
        [.. window.GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text ?? "")
            .Concat(window.GetVisualDescendants().OfType<Label>().Select(label => label.Content as string ?? ""))];
}

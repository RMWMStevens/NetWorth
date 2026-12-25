using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using NetWorth.App;
using NetWorth.DAL;
using NetWorth.Lib;

namespace NetWorth.Tests;

/// <summary>The two new screens in the real window: they open from the navigation and their controls keep 44 px.</summary>
public sealed class ImportHouseholdScreenTests
{
    [AvaloniaFact]
    public void Navigation_ToImport_ShowsTheImportScreenWithReadableControls()
    {
        using var temp = new TempFolder();
        var vault = new Vault(temp.PathTo("data"), new FakeKeyProtector());
        using var session = MemoryDatabase.Open();
        var window = new MainWindow(session, vault, Language.English, _ => { });
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var main = (MainViewModel)window.DataContext!;

        main.Selected = main.Screens.Single(item => item.Screen == Screen.Import);
        Dispatcher.UIThread.RunJobs();

        var view = window.FindControl<ImportView>("ImportView")!;
        Assert.True(view.IsVisible);
        Assert.False(window.FindControl<SharedAccountView>("SharedAccountView")!.IsVisible);
        var model = (ImportViewModel)view.DataContext!;
        // The drop area takes files, and the choose button is a 44 px target with a name.
        var dropArea = view.FindControl<Grid>("DropArea")!;
        Assert.True(DragDrop.GetAllowDrop(dropArea));
        var choose = view.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, model.Texts.ChooseFiles));
        Assert.True(choose.Bounds.Height >= 44, $"'Choose files' is {choose.Bounds.Height} high");
        Assert.False(string.IsNullOrEmpty(ControlAutomationPeer.CreatePeerForElement(choose).GetName()));

        // A picked file shows the ready table and the Import button with its count.
        var path = temp.PathTo("rabobank.csv");
        File.Copy(TestFiles.PathOf("rabobank.csv"), path);
        model.UseFiles([path]);
        model.Accounts[0].ChooseOwner(AccountOwner.Me);
        Dispatcher.UIThread.RunJobs();
        var import = view.FindControl<Button>("ImportButton")!;
        Assert.True(import.IsEffectivelyVisible);
        Assert.True(import.IsEnabled);
        Assert.Equal(model.ImportButtonText, import.Content);
        Assert.True(import.Bounds.Height >= 44, $"Import is {import.Bounds.Height} high");
        Assert.Single(view.GetVisualDescendants().OfType<ListBox>(), list => list.Classes.Contains("table") && list.IsEffectivelyVisible);
        window.Close();
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public async Task Drop_OnTheDropArea_GoesThroughTheSameChecksAsAPick()
    {
        using var temp = new TempFolder();
        var vault = new Vault(temp.PathTo("data"), new FakeKeyProtector());
        using var session = MemoryDatabase.Open();
        var window = new MainWindow(session, vault, Language.English, _ => { });
        try
        {
            window.Show();
            var main = (MainViewModel)window.DataContext!;
            main.Selected = main.Screens.Single(item => item.Screen == Screen.Import);
            Dispatcher.UIThread.RunJobs();
            var view = window.FindControl<ImportView>("ImportView")!;
            var model = (ImportViewModel)view.DataContext!;
            var dropArea = view.FindControl<Grid>("DropArea")!;

            // A dropped file is read like a picked one.
            var good = temp.PathTo("rabobank.csv");
            File.Copy(TestFiles.PathOf("rabobank.csv"), good);
            await Drop(window, dropArea, good);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("rabobank.csv", Assert.Single(model.ReadyRows).FileName);

            // A dropped file that is not a bank export shows the same refusal as a picked one.
            var bad = temp.PathTo("unknown.csv");
            File.WriteAllText(bad, "First,Second\nVoorbeeldregel,1\n");
            await Drop(window, dropArea, bad);
            Dispatcher.UIThread.RunJobs();
            Assert.NotNull(model.Error);
            Assert.Contains("unknown.csv", model.Error, StringComparison.Ordinal);
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    private static async Task Drop(TopLevel topLevel, Control target, params string[] paths)
    {
        var data = new DataTransfer();
        foreach (var path in paths)
        {
            var file = await topLevel.StorageProvider.TryGetFileFromPathAsync(path);
            Assert.NotNull(file);
            data.Add(DataTransferItem.CreateFile(file));
        }

        target.RaiseEvent(new DragEventArgs(DragDrop.DropEvent, data, target, default, KeyModifiers.None));
    }

    [AvaloniaFact]
    public void Report_Buttons_OpenTheOverviewAndHouseholdOnTheAccount()
    {
        using var temp = new TempFolder();
        var vault = new Vault(temp.PathTo("data"), new FakeKeyProtector());
        using var session = MemoryDatabase.Open();
        var window = new MainWindow(session, vault, Language.English, _ => { });
        try
        {
            window.Show();
            var main = (MainViewModel)window.DataContext!;
            main.Selected = main.Screens.Single(item => item.Screen == Screen.Import);
            Dispatcher.UIThread.RunJobs();
            var view = window.FindControl<ImportView>("ImportView")!;
            var model = (ImportViewModel)view.DataContext!;
            var path = temp.PathTo("trade-republic.csv");
            File.Copy(TestFiles.PathOf("trade-republic.csv"), path);
            model.UseFiles([path]);
            model.Accounts[0].ChooseOwner(AccountOwner.Me);
            model.Import();
            Dispatcher.UIThread.RunJobs();

            // Fill in the IBAN opens Household on that account.
            var entry = Assert.Single(model.LookAtEntries, e => e.ActionText == model.Texts.FillInIban);
            var fillIn = view.GetVisualDescendants().OfType<Button>().First(b => Equals(b.Content, model.Texts.FillInIban));
            fillIn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(Screen.Household, main.Selected.Screen);
            var household = (HouseholdViewModel)window.FindControl<HouseholdView>("HouseholdView")!.DataContext!;
            Assert.Equal(entry.AccountId, household.Selected?.Id);

            // Show the overview opens the Overview.
            main.Selected = main.Screens.Single(item => item.Screen == Screen.Import);
            Dispatcher.UIThread.RunJobs();
            var showOverview = view.GetVisualDescendants().OfType<Button>().First(b => Equals(b.Content, model.Texts.ShowOverview));
            showOverview.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(Screen.Overview, main.Selected.Screen);
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    [AvaloniaFact]
    public void LanguageSwitch_OnBothScreens_KeepsTheChosenIndices()
    {
        using var temp = new TempFolder();
        var vault = new Vault(temp.PathTo("data"), new FakeKeyProtector());
        using var session = MemoryDatabase.Open();
        var path = temp.PathTo("rabobank.csv");
        File.Copy(TestFiles.PathOf("rabobank.csv"), path);
        new BankImporter().ImportFile(session, path, new Dictionary<AccountKey, NewAccountChoice>());
        var window = new MainWindow(session, vault, Language.English, _ => { });
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var main = (MainViewModel)window.DataContext!;

        // Household: choose an owner and a level, then switch the language. The new name lists
        // clear the combo boxes, and the -1 they report must not reach the view model.
        main.Selected = main.Screens.Single(item => item.Screen == Screen.Household);
        Dispatcher.UIThread.RunJobs();
        var householdView = window.FindControl<HouseholdView>("HouseholdView")!;
        var household = (HouseholdViewModel)householdView.DataContext!;
        household.OwnerIndex = (int)AccountOwner.Partner;
        household.LevelIndex = (int)AccountLevel.AmountsAndCategories;

        window.FindControl<ComboBox>("LanguageBox")!.SelectedIndex = (int)Language.Dutch;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal((int)AccountOwner.Partner, household.OwnerIndex);
        Assert.Equal((int)AccountLevel.AmountsAndCategories, household.LevelIndex);
        Assert.Equal((int)AccountLevel.AmountsAndCategories, householdView.FindControl<ComboBox>("LevelBox")!.SelectedIndex);

        // The account rows are drawn in the new language, and the selection is still there.
        var accountId = session.FindAccount("NL00TEST0000000001", "EUR")!.Id;
        Assert.True(household.HasSelection);
        Assert.Equal(accountId, household.Selected!.Id);
        var drawn = householdView.FindControl<ListBox>("AccountList")!.GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text).ToList();
        Assert.Contains("Ik", drawn);
        Assert.Contains("Alles", drawn);

        // Import: pick a file with a second, new account, choose for it, and switch back.
        main.Selected = main.Screens.Single(item => item.Screen == Screen.Import);
        Dispatcher.UIThread.RunJobs();
        var other = temp.PathTo("rabobank-two-accounts.csv");
        File.Copy(TestFiles.PathOf("rabobank-two-accounts.csv"), other);
        var import = (ImportViewModel)window.FindControl<ImportView>("ImportView")!.DataContext!;
        import.UseFiles([other]);
        var preview = import.Accounts.Single(item => item.Account.Iban == "NL00TEST0000000002");
        preview.ChooseOwner(AccountOwner.Partner);
        preview.LevelIndex = (int)AccountLevel.BalancesOnly;

        window.FindControl<ComboBox>("LanguageBox")!.SelectedIndex = (int)Language.English;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(AccountOwner.Partner, preview.Owner);
        Assert.Equal((int)AccountLevel.BalancesOnly, preview.LevelIndex);
        window.Close();
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void Import_WithoutProof_WaitsForAnOwnerAndSaysWhy()
    {
        using var temp = new TempFolder();
        var vault = new Vault(temp.PathTo("data"), new FakeKeyProtector());
        using var session = MemoryDatabase.Open();
        var path = temp.PathTo("rabobank.csv");
        File.Copy(TestFiles.PathOf("rabobank.csv"), path);
        var window = new MainWindow(session, vault, Language.English, _ => { });
        try
        {
            window.Show();
            window.Width = 1920;
            window.Height = 1080;
            var main = (MainViewModel)window.DataContext!;
            main.Selected = main.Screens.Single(item => item.Screen == Screen.Import);
            Dispatcher.UIThread.RunJobs();

            var view = window.FindControl<ImportView>("ImportView")!;
            var model = (ImportViewModel)view.DataContext!;
            model.UseFiles([path]);
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();

            // Nothing proves whose the account is: Import waits and says why.
            var import = view.FindControl<Button>("ImportButton")!;
            Assert.False(import.IsEnabled);
            Assert.Equal(model.ImportButtonText, import.Content);
            var drawn = view.GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text).ToList();
            Assert.Contains(string.Format(model.Texts.ChooseOwnerFirst, "NL00 TEST 0000 0000 01"), drawn);

            // The owner box starts at "Choose…", is 44 px high and has a name for a screen reader.
            var ownerBox = view.GetVisualDescendants().OfType<ComboBox>().First(box => box.Name == "OwnerBox");
            Assert.True(ownerBox.Bounds.Height >= 44, $"the owner box is {ownerBox.Bounds.Height} high");
            Assert.Equal(model.Accounts[0].OwnerBoxName, AutomationProperties.GetName(ownerBox));
            Assert.Equal(model.Texts.OwnerChoose, model.Accounts[0].OwnerNames[0]);
            Assert.Equal(0, ownerBox.SelectedIndex);

            // Choosing an owner enables Import and clears the reason.
            model.Accounts[0].ChooseOwner(AccountOwner.Me);
            Dispatcher.UIThread.RunJobs();
            Assert.True(import.IsEnabled);
            Assert.Null(model.ImportHint);
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    // 960 by 520 is a full screen of 1920 by 1080 at 200% zoom.
    [AvaloniaFact]
    public void Household_WithATradeRepublicAccountAtDoubleZoom_ScrollsToTheEndOfThePage()
    {
        using var temp = new TempFolder();
        var vault = new Vault(temp.PathTo("data"), new FakeKeyProtector());
        using var session = MemoryDatabase.Open();
        session.AddAccount(new Account { Iban = "Trade Republic", Currency = "EUR", Bank = Bank.TradeRepublic });
        var window = new MainWindow(session, vault, Language.Dutch, _ => { });
        window.Show();
        window.Width = 960;
        window.Height = 520;
        var main = (MainViewModel)window.DataContext!;

        main.Selected = main.Screens.Single(item => item.Screen == Screen.Household);
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();

        var view = window.FindControl<HouseholdView>("HouseholdView")!;
        var page = view.FindControl<ScrollViewer>("PageScroller")!;
        Assert.True(page.Extent.Height > page.Viewport.Height, $"the page is {page.Extent.Height} high in {page.Viewport.Height}");
        Assert.True(Bottom(page, view) <= view.Bounds.Height, "the scroll area runs off the screen");

        // The warning before a Save that deletes details is in view with the level that causes it:
        // the combo has focus, the pick makes the warning appear, and it scrolls into view.
        var model = (HouseholdViewModel)view.DataContext!;
        view.FindControl<ComboBox>("LevelBox")!.Focus(NavigationMethod.Tab);
        Settle();
        model.LevelIndex = (int)AccountLevel.BalancesOnly;
        Settle();
        var warning = view.FindControl<TextBlock>("NoteText")!;
        Assert.Equal(model.Texts.LevelStricterNote, warning.Text);
        Assert.True(warning.Bounds.Height > 0 && InView(warning, page), "the warning is not in view");

        // Tab to the last control of the account form: the (i) with the IBAN note is in view with it.
        var ibanBox = view.FindControl<TextBox>("IbanBox")!;
        ibanBox.Focus(NavigationMethod.Tab);
        Settle();
        var info = ibanBox.FindAncestorOfType<MoreInfo>()!.GetVisualDescendants().OfType<MoreInfoButton>().Single();
        Assert.True(InView(info, page), "the (i) of the IBAN note is not in view");

        // Tab reaches the last control of the page.
        view.FindControl<Button>("AddOwnIbanButton")!.Focus(NavigationMethod.Tab);
        Settle();
        Assert.True(InView(view.FindControl<Button>("AddOwnIbanButton")!, page), "Add is not in view");
        window.Close();
        Dispatcher.UIThread.RunJobs();
    }

    private static double Bottom(Control control, Visual root) =>
        control.TranslatePoint(new Point(0, control.Bounds.Height), root)!.Value.Y;

    private static bool InView(Control control, ScrollViewer page) =>
        control.TranslatePoint(new Point(0, 0), page)!.Value.Y >= 0 && Bottom(control, page) <= page.Bounds.Height;

    private static void Settle()
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void Navigation_ToHousehold_ShowsTheAccountsAndTheEditor()
    {
        using var temp = new TempFolder();
        var vault = new Vault(temp.PathTo("data"), new FakeKeyProtector());
        using var session = MemoryDatabase.Open();
        var path = temp.PathTo("rabobank.csv");
        File.Copy(TestFiles.PathOf("rabobank.csv"), path);
        new BankImporter().ImportFile(session, path, new Dictionary<AccountKey, NewAccountChoice>());
        var window = new MainWindow(session, vault, Language.English, _ => { });
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var main = (MainViewModel)window.DataContext!;

        main.Selected = main.Screens.Single(item => item.Screen == Screen.Household);
        Dispatcher.UIThread.RunJobs();

        var view = window.FindControl<HouseholdView>("HouseholdView")!;
        Assert.True(view.IsVisible);
        var texts = view.GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text).ToList();
        Assert.Contains("NL00 TEST 0000 0000 01", texts);
        // The account, its kind, owner and level, and whose an IBAN to add is.
        var comboBoxes = view.GetVisualDescendants().OfType<ComboBox>().Where(box => box.IsEffectivelyVisible).ToList();
        Assert.Equal(5, comboBoxes.Count);
        Assert.All(comboBoxes, box => Assert.True(box.Bounds.Height >= 44, $"a box is {box.Bounds.Height} high"));
        var save = view.FindControl<Button>("SaveButton")!;
        Assert.True(save.Bounds.Height >= 44, $"Save is {save.Bounds.Height} high");

        // Own accounts without a bank file: type one, and its row and Remove show.
        var model = (HouseholdViewModel)view.DataContext!;
        view.FindControl<TextBox>("NewIbanBox")!.Text = "NL00 TEST 0000 0000 09";
        view.FindControl<TextBox>("NewIbanNameBox")!.Text = "Spaarrekening";
        var add = view.FindControl<Button>("AddOwnIbanButton")!;
        add.Focus(NavigationMethod.Tab);
        window.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None);
        window.KeyReleaseQwerty(PhysicalKey.Space, RawInputModifiers.None);
        Settle();

        var row = Assert.Single(model.OwnIbans);
        Assert.Equal("NL00TEST0000000009", row.Iban);
        var list = view.FindControl<ListBox>("OwnIbanList")!;
        Assert.Equal(model.Texts.OwnIbansTitle, AutomationProperties.GetName(list));
        var item = Assert.Single(list.GetVisualDescendants().OfType<ListBoxItem>());
        Assert.Equal(row.AutomationName, AutomationProperties.GetName(item));
        // A table row is 30 px high; whose and Remove show once a row is picked.
        Assert.True(item.Bounds.Height >= 30, $"the row is {item.Bounds.Height} high");
        model.SelectedOwnIban = row;
        Settle();
        var remove = view.FindControl<Button>("RemoveOwnIbanButton")!;
        Assert.All(
            new Control[] { remove, add, view.FindControl<TextBox>("NewIbanBox")!, view.FindControl<TextBox>("NewIbanNameBox")!, view.FindControl<ComboBox>("NewOwnerBox")!, view.FindControl<ComboBox>("OwnOwnerBox")! },
            control => Assert.True(control.Bounds.Height >= 44, $"{control.Name} is {control.Bounds.Height} high"));
        Assert.Equal(model.Texts.OwnIbanLabel, AutomationProperties.GetName(view.FindControl<TextBox>("NewIbanBox")!));
        Assert.Equal(model.Texts.OwnIbanNameOptional, AutomationProperties.GetName(view.FindControl<TextBox>("NewIbanNameBox")!));

        // A pick that cannot be saved goes back, so the box shows what the database holds.
        using (var command = session.Connection.CreateCommand())
        {
            command.CommandText = "CREATE TEMP TRIGGER NoChange BEFORE UPDATE ON OwnIbans BEGIN SELECT RAISE(ABORT, 'no'); END";
            command.ExecuteNonQuery();
        }

        var owner = view.FindControl<ComboBox>("OwnOwnerBox")!;
        model.SelectedOwnIban = row;
        Settle();
        owner.SelectedIndex = 2;
        Settle();
        Assert.True(model.HasOwnError);
        Assert.Equal(0, owner.SelectedIndex);
        window.Close();
        Dispatcher.UIThread.RunJobs();
    }
}

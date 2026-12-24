using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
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
        vault.Create(RecoveryKey.Generate());
        using var session = vault.OpenWithWindowsKey();
        var window = new MainWindow(session, vault, Language.English, _ => { });
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var main = (MainViewModel)window.DataContext!;

        main.Selected = main.Screens.Single(item => item.Screen == Screen.Import);
        Dispatcher.UIThread.RunJobs();

        var view = window.FindControl<ImportView>("ImportView")!;
        Assert.True(view.IsVisible);
        Assert.False(window.FindControl<ScrollViewer>("PlaceholderView")!.IsVisible);
        var buttons = view.GetVisualDescendants().OfType<Button>().ToList();
        Assert.Equal(2, buttons.Count);
        Assert.All(buttons, button => Assert.True(button.Bounds.Height >= 44, $"'{button.Content}' is {button.Bounds.Height} high"));
        window.Close();
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void LanguageSwitch_OnBothScreens_KeepsTheChosenIndices()
    {
        using var temp = new TempFolder();
        var vault = new Vault(temp.PathTo("data"), new FakeKeyProtector());
        vault.Create(RecoveryKey.Generate());
        using var session = vault.OpenWithWindowsKey();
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
        var drawn = householdView.GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text).ToList();
        Assert.Contains(drawn, text => text is not null && text.Contains("Ik, Alles", StringComparison.Ordinal));

        // Import: pick a file with a second, new account, choose for it, and switch back.
        main.Selected = main.Screens.Single(item => item.Screen == Screen.Import);
        Dispatcher.UIThread.RunJobs();
        var other = temp.PathTo("rabobank-two-accounts.csv");
        File.Copy(TestFiles.PathOf("rabobank-two-accounts.csv"), other);
        var import = (ImportViewModel)window.FindControl<ImportView>("ImportView")!.DataContext!;
        import.UseFiles([other]);
        var preview = import.Accounts.Single(item => item.Account.Iban == "NL00TEST0000000002");
        preview.OwnerIndex = (int)AccountOwner.Partner;
        preview.LevelIndex = (int)AccountLevel.BalancesOnly;

        window.FindControl<ComboBox>("LanguageBox")!.SelectedIndex = (int)Language.English;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal((int)AccountOwner.Partner, preview.OwnerIndex);
        Assert.Equal((int)AccountLevel.BalancesOnly, preview.LevelIndex);
        window.Close();
        Dispatcher.UIThread.RunJobs();
    }

    // 960 by 520 is a full screen of 1920 by 1080 at 200% zoom.
    [AvaloniaFact]
    public void Household_WithATradeRepublicAccountAtDoubleZoom_ScrollsToTheEndOfTheForm()
    {
        using var temp = new TempFolder();
        var vault = new Vault(temp.PathTo("data"), new FakeKeyProtector());
        vault.Create(RecoveryKey.Generate());
        using var session = vault.OpenWithWindowsKey();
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
        var form = view.FindControl<ScrollViewer>("AccountForm")!;
        Assert.True(form.Extent.Height > form.Viewport.Height, $"the form is {form.Extent.Height} high in {form.Viewport.Height}");
        Assert.True(Bottom(form, view) <= view.Bounds.Height, "the scroll area runs off the screen");

        // Tab to the last control: the form scrolls, and the IBAN note is in view with it.
        view.FindControl<TextBox>("IbanBox")!.Focus(NavigationMethod.Tab);
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
        var ibanNote = view.FindControl<TextBlock>("IbanNoteText")!;
        var ibanNoteTop = ibanNote.TranslatePoint(new Point(0, 0), form)!.Value.Y;
        Assert.True(ibanNoteTop >= 0, $"the IBAN note starts at {ibanNoteTop}");
        Assert.True(Bottom(ibanNote, form) <= form.Bounds.Height, $"the IBAN note ends at {Bottom(ibanNote, form)} in {form.Bounds.Height}");

        // The warning before a Save that deletes details is in view without scrolling.
        var model = (HouseholdViewModel)view.DataContext!;
        model.LevelIndex = (int)AccountLevel.BalancesOnly;
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
        var warning = view.FindControl<TextBlock>("NoteText")!;
        Assert.Equal(model.Texts.LevelStricterNote, warning.Text);
        Assert.True(warning.Bounds.Height > 0 && Bottom(warning, view) <= form.TranslatePoint(new Point(0, 0), view)!.Value.Y,
            "the warning is not above the scroll area");
        window.Close();
        Dispatcher.UIThread.RunJobs();
    }

    private static double Bottom(Control control, Visual root) =>
        control.TranslatePoint(new Point(0, control.Bounds.Height), root)!.Value.Y;

    [AvaloniaFact]
    public void Navigation_ToHousehold_ShowsTheAccountsAndTheEditor()
    {
        using var temp = new TempFolder();
        var vault = new Vault(temp.PathTo("data"), new FakeKeyProtector());
        vault.Create(RecoveryKey.Generate());
        using var session = vault.OpenWithWindowsKey();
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
        Assert.Contains(texts, text => text is not null && text.Contains("NL00TEST0000000001", StringComparison.Ordinal));
        var comboBoxes = view.GetVisualDescendants().OfType<ComboBox>().ToList();
        Assert.Equal(2, comboBoxes.Count);
        Assert.All(comboBoxes, box => Assert.True(box.Bounds.Height >= 44, $"a box is {box.Bounds.Height} high"));
        var save = view.GetVisualDescendants().OfType<Button>().Single();
        Assert.True(save.Bounds.Height >= 44, $"Save is {save.Bounds.Height} high");
        window.Close();
        Dispatcher.UIThread.RunJobs();
    }
}

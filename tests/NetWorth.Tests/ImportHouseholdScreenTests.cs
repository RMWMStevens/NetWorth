using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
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
        new RabobankImporter().ImportFile(session, path, new Dictionary<AccountKey, NewAccountChoice>());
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

    [AvaloniaFact]
    public void Navigation_ToHousehold_ShowsTheAccountsAndTheEditor()
    {
        using var temp = new TempFolder();
        var vault = new Vault(temp.PathTo("data"), new FakeKeyProtector());
        vault.Create(RecoveryKey.Generate());
        using var session = vault.OpenWithWindowsKey();
        var path = temp.PathTo("rabobank.csv");
        File.Copy(TestFiles.PathOf("rabobank.csv"), path);
        new RabobankImporter().ImportFile(session, path, new Dictionary<AccountKey, NewAccountChoice>());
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

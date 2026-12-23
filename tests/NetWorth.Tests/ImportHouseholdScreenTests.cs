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
        var window = new MainWindow(session, vault, Language.English);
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
    public void Navigation_ToHousehold_ShowsTheAccountsAndTheEditor()
    {
        using var temp = new TempFolder();
        var vault = new Vault(temp.PathTo("data"), new FakeKeyProtector());
        vault.Create(RecoveryKey.Generate());
        using var session = vault.OpenWithWindowsKey();
        var path = temp.PathTo("rabobank.csv");
        File.Copy(TestFiles.PathOf("rabobank.csv"), path);
        new RabobankImporter().ImportFile(session, path, new Dictionary<AccountKey, NewAccountChoice>());
        var window = new MainWindow(session, vault, Language.English);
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

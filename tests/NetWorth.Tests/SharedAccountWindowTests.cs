using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using NetWorth.App;
using NetWorth.DAL;
using NetWorth.Lib;

namespace NetWorth.Tests;

/// <summary>The Shared account screen in the real window.</summary>
public class SharedAccountWindowTests
{
    [AvaloniaTheory]
    [InlineData(1920, 1080, Language.English)]
    [InlineData(680, 800, Language.Dutch)]
    public void SharedAccount_ShowsTheSplitAndTheCosts(int width, int height, Language language)
    {
        using var temp = new TempFolder();
        var vault = new Vault(temp.PathTo("data"), new FakeKeyProtector());
        vault.Create(RecoveryKey.Generate());
        using var session = vault.OpenWithWindowsKey();
        var today = DateOnly.FromDateTime(DateTime.Today);
        var lastMonth = new DateOnly(today.Year, today.Month, 1).AddMonths(-1);
        var mine = session.AddAccount(1);
        var partner = session.AddAccount(2, AccountOwner.Partner);
        var joint = session.AddAccount(3, AccountOwner.Both);
        for (var back = 11; back >= 0; back--)
        {
            var month = lastMonth.AddMonths(-back);
            session.Pay(mine, month, 320_000, Category.Income, "Werkgever Voorbeeld");
            session.Pay(partner, month, 260_000, Category.Income, "Werkgever Voorbeeld");
            session.Pay(joint, month, 140_000, otherIban: mine.Iban);
            session.Pay(joint, month, 110_000, otherIban: partner.Iban);
            session.Pay(joint, month.AddDays(1), -120_000, Category.Housing, "Verhuur Voorbeeld");
            session.Pay(joint, month.AddDays(2), -64_000, Category.Groceries, "Winkel Voorbeeld");
            session.Pay(joint, month.AddDays(3), -23_000, Category.Energy, "Stroom Voorbeeld");
        }

        var window = new MainWindow(session, vault, language, _ => { });
        window.Show();
        try
        {
            window.Width = width;
            window.Height = height;
            var main = (MainViewModel)window.DataContext!;
            main.Selected = main.Screens.Single(item => item.Screen == Screen.SharedAccount);
            Settle();

            var view = Find<SharedAccountView>(window, "SharedAccountView");
            Assert.True(view.IsVisible);
            var filters = Find<FiltersView>(window, "FiltersView");
            Assert.True(filters.IsVisible);
            var model = (SharedAccountViewModel)view.DataContext!;
            var drawn = view.GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text).ToList();
            Assert.All(model.Rows, row => Assert.Contains(row.Mine, drawn));
            Assert.All(model.Costs, cost => Assert.Contains(cost.Name, drawn));
            Assert.All(Find<ItemsControl>(view, "SplitRows").GetVisualDescendants().OfType<Grid>(), row => Assert.True(row.Bounds.Height >= 30, $"a row is {row.Bounds.Height} high"));
            var bar = Find<SplitBar>(view, "PaidBar");
            Assert.True(bar.Bounds.Width > 100, $"the bar is {bar.Bounds.Width} wide");
            var peer = ControlAutomationPeer.CreatePeerForElement(bar);
            Assert.Equal(AutomationControlType.Image, peer.GetAutomationControlType());
            Assert.Equal(model.BarName, peer.GetName());

            var split = Find<Border>(view, "SplitPanel");
            var costs = Find<Border>(view, "CostsPanel");
            var splitEnd = split.TranslatePoint(new Point(split.Bounds.Width, split.Bounds.Height), view)!.Value;
            var costsStart = costs.TranslatePoint(new Point(0, 0), view)!.Value;
            if (width < 1040)
                Assert.True(costsStart.Y >= splitEnd.Y, "the costs do not sit under the split");
            else
                Assert.True(costsStart.X >= splitEnd.X, "the costs do not sit next to the split");

            // Both people are shown in full here, so the half-share note does not apply.
            var filterModel = (FiltersViewModel)filters.DataContext!;
            filterModel.PersonIndex = (int)PersonFilter.Me;
            Assert.False(filterModel.HasJointNote);
            main.Selected = main.Screens.Single(item => item.Screen == Screen.Spending);
            Settle();
            Assert.True(filterModel.HasJointNote);
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    private static void Settle()
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    private static T Find<T>(Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().First(control => control.Name == name);
}

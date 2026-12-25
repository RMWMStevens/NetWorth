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

/// <summary>The Fixed costs screen and the overview's panel of things to look at, in the real window.</summary>
public class FixedCostsWindowTests
{
    [AvaloniaTheory]
    [InlineData(1920, 1080)]
    [InlineData(1360, 800)]
    [InlineData(680, 800)]
    public void FixedCosts_ShowsItsTableAndSidePanel_AtEveryWidth(int width, int height)
    {
        using var temp = new TempFolder();
        var (window, session) = Open(temp, width, height, Screen.FixedCosts);
        try
        {
            var view = Find<FixedCostsView>(window, "FixedCostsView");
            Assert.True(view.IsVisible);
            Assert.True(Find<FiltersView>(window, "FiltersView").IsVisible);
            var model = (FixedCostsViewModel)view.DataContext!;
            Assert.Equal(5, model.Rows.Count);

            var drawn = Find<StackPanel>(view, "CostTable").GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text).ToList();
            Assert.All(model.Rows, row => Assert.Contains(row.Payee, drawn));

            var costs = Find<Border>(view, "CostsPanel");
            var side = Find<Border>(view, "SidePanel");
            var costsEnd = costs.TranslatePoint(new Point(costs.Bounds.Width, costs.Bounds.Height), view)!.Value;
            var sideStart = side.TranslatePoint(new Point(0, 0), view)!.Value;
            if (width < 1040)
                Assert.True(sideStart.Y >= costsEnd.Y, "the side panel does not sit under the table");
            else
                Assert.True(sideStart.X >= costsEnd.X, "the side panel does not sit next to the table");

            // On a narrow window the arrow keys reach the columns that are cut off.
            var scroll = Find<ScrollViewer>(view, "CostScroll");
            if (scroll.Extent.Width > scroll.Viewport.Width)
            {
                Assert.True(scroll.Focus(NavigationMethod.Tab));
                Dispatcher.UIThread.RunJobs();
                window.KeyPress(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null);
                Dispatcher.UIThread.RunJobs();
                Assert.True(scroll.Offset.X > 0, "the right arrow did not scroll");
            }
            else
            {
                Assert.True(width > 680, "the table should be cut off at 680 wide");
            }
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
            session.Dispose();
        }
    }

    [AvaloniaTheory]
    [InlineData(Language.English)]
    [InlineData(Language.Dutch)]
    public void Overview_WithPriceRisesAndSpikes_FitsA1920x1080ScreenWithoutScrolling(Language language)
    {
        using var temp = new TempFolder();
        var (window, session) = Open(temp, 1920, 1080, Screen.Overview, language);
        try
        {
            var overview = Find<OverviewView>(window, "OverviewView");
            var model = (OverviewViewModel)overview.DataContext!;
            // The fullest list: the waiting payments, 2 price rises and 1 category.
            Assert.Equal(1, model.WaitingCount);
            Assert.Equal(4, model.Notices.Count);
            Assert.True(model.HasMoreNotices);
            Assert.True(Find<Border>(overview, "NoticesPanel").IsVisible);
            var scroll = overview.GetVisualDescendants().OfType<ScrollViewer>().Single();
            Assert.True(
                scroll.Extent.Height <= scroll.Viewport.Height,
                $"the content is {scroll.Extent.Height} high in a viewport of {scroll.Viewport.Height}");
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
            session.Dispose();
        }
    }

    // Five fixed costs of which four went up, and four categories far above usual in the last full
    // month: more of both than the overview lists.
    private static (MainWindow Window, VaultSession Session) Open(TempFolder temp, int width, int height, Screen screen, Language language = Language.English)
    {
        var vault = new Vault(temp.PathTo("data"), new FakeKeyProtector());
        vault.Create(RecoveryKey.Generate());
        var session = vault.OpenWithWindowsKey();
        var account = session.AddAccount(1);
        session.AddAccount(2, AccountOwner.Partner);
        var today = DateOnly.FromDateTime(DateTime.Today);
        var lastMonth = new DateOnly(today.Year, today.Month, 1).AddMonths(-1);
        Category[] spiking = [Category.Groceries, Category.Leisure, Category.Transport, Category.Holiday];
        for (var back = 13; back >= 0; back--)
        {
            var month = lastMonth.AddMonths(-back);
            session.Pay(account, month, 400_000, Category.Income, "Werkgever Voorbeeld");
            for (var cost = 1; cost <= 5; cost++)
            {
                session.Pay(account, month.AddDays(cost), back == 0 && cost > 1 ? -5_000 - cost * 100 : -5_000, Category.Phone, $"Abonnement Voorbeeld {cost}");
            }

            foreach (var category in spiking)
            {
                // One payee per month, so these are no fixed cost.
                session.Pay(account, month.AddDays(20), back == 0 ? -30_000 : -10_000, category, $"Winkel {category} {back}");
            }
        }

        // Without a category, with a word only the fixed costs' category knows: it waits for one.
        session.Pay(account, lastMonth.AddDays(10), -1_000, payee: "Abonnement Nieuw");

        var window = new MainWindow(session, vault, language, _ => { });
        window.Show();
        window.Width = width;
        window.Height = height;
        var main = (MainViewModel)window.DataContext!;
        main.Selected = main.Screens.Single(item => item.Screen == screen);
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
        return (window, session);
    }

    private static T Find<T>(Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().First(control => control.Name == name);
}

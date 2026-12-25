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

/// <summary>The overview's forecast until the next salary, in the real window.</summary>
public class ForecastWindowTests
{
    [AvaloniaTheory]
    [InlineData(1920, 1080, Language.English)]
    [InlineData(1920, 1080, Language.Dutch)]
    [InlineData(1360, 800, Language.Dutch)]
    [InlineData(680, 800, Language.Dutch)]
    public void Overview_ShowsTheForecast_AndFitsA1920x1080Screen(int width, int height, Language language)
    {
        using var temp = new TempFolder();
        var (window, session) = Open(temp, width, height, language);
        try
        {
            var overview = Find<OverviewView>(window, "OverviewView");
            var model = (OverviewViewModel)overview.DataContext!;
            Assert.True(model.HasForecast, model.Forecast.Text);
            // Some payments are still to come, so the longest line of the panel is filled in.
            Assert.DoesNotContain(": 0)", model.Forecast.Text, StringComparison.Ordinal);
            var panel = Find<Border>(overview, "ForecastBox");
            var chart = panel.GetVisualDescendants().OfType<ForecastChart>().Single();
            Assert.True(chart.Bounds.Width > 0 && chart.Bounds.Height >= 110, $"the chart is {chart.Bounds.Width}x{chart.Bounds.Height}");
            var peer = ControlAutomationPeer.CreatePeerForElement(chart);
            Assert.Equal(AutomationControlType.Image, peer.GetAutomationControlType());
            Assert.Equal(model.Texts.UntilNextSalary, peer.GetName());
            var cells = panel.GetVisualDescendants().OfType<TextBlock>().Where(block =>
                block.IsEffectivelyVisible && block.TextWrapping == Avalonia.Media.TextWrapping.NoWrap && !string.IsNullOrEmpty(block.Text));
            foreach (var block in cells)
            {
                Assert.True(block.Bounds.Width + 1 >= OverviewWindowTests.TextWidth(block), $"'{block.Text}' is clipped");
            }

            if (width == 1920)
            {
                var scroll = overview.GetVisualDescendants().OfType<ScrollViewer>().Single();
                Assert.True(
                    scroll.Extent.Height <= scroll.Viewport.Height,
                    $"the content is {scroll.Extent.Height} high in a viewport of {scroll.Viewport.Height}");
                var chartPanel = Find<Border>(overview, "ChartPanel");
                var right = chartPanel.TranslatePoint(new Point(chartPanel.Bounds.Width, 0), overview)!.Value.X;
                var left = panel.TranslatePoint(new Point(0, 0), overview)!.Value.X;
                Assert.True(left >= right, "the forecast does not sit next to the net worth chart");
            }

            model.ToggleForecastTable();
            Dispatcher.UIThread.RunJobs();
            var table = Find<StackPanel>(overview, "ForecastTable");
            Assert.True(table.IsVisible);
            var drawn = table.GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text).ToList();
            Assert.All(model.Forecast.Rows, row => Assert.Contains(row.Date, drawn));
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
            session.Dispose();
        }
    }

    // A salary, fixed costs of which some went up, a transfer to savings and four categories far
    // above usual, up to yesterday, so the forecast and everything around it has something to show.
    private static (MainWindow Window, VaultSession Session) Open(TempFolder temp, int width, int height, Language language)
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
            session.Pay(account, today.AddDays(-20).AddMonths(-back), 400_000, Category.Income, "Werkgever Voorbeeld");
            for (var cost = 1; cost <= 5; cost++)
            {
                // Paid 21 to 25 days ago, so the next ones fall before the salary.
                session.Pay(account, today.AddDays(cost - 26).AddMonths(-back), back == 0 && cost > 1 ? -5_000 - cost * 100 : -5_000, Category.Phone, $"Abonnement Voorbeeld {cost}");
            }

            session.Pay(account, today.AddDays(-5).AddMonths(-back), -20_000, Category.OwnTransfer, "Spaarrekening Voorbeeld");
            foreach (var category in spiking)
            {
                // One payee per month, so these are no fixed cost.
                session.Pay(account, lastMonth.AddMonths(-back).AddDays(20), back == 0 ? -30_000 : -10_000, category, $"Winkel {category} {back}");
            }
        }

        session.Pay(account, today.AddDays(-1), -1_500, Category.Groceries, "Kiosk Voorbeeld");
        // The made-up payments carry no balance, so the account gets one.
        session.SetMonthlyBalance(new MonthlyBalance
        {
            AccountId = account.Id,
            Month = BalanceSeries.MonthOf(today.AddDays(-1)),
            BalanceDate = today.AddDays(-1),
            BalanceCents = 850_000,
        });
        var window = new MainWindow(session, vault, language, _ => { });
        window.Show();
        window.Width = width;
        window.Height = height;
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
        return (window, session);
    }

    private static T Find<T>(Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().First(control => control.Name == name);
}

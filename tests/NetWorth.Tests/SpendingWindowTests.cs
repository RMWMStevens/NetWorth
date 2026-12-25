using Avalonia;
using Avalonia.Automation.Peers;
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

/// <summary>
/// The Spending screen and the overview's spending panels in the real window, with payments in every
/// category for the thirteen months before this one, so every row the screens can hold is there.
/// </summary>
public class SpendingWindowTests
{
    [AvaloniaTheory]
    [InlineData(1920, 1080)]
    [InlineData(1360, 800)]
    [InlineData(680, 800)]
    public void Spending_ShowsItsRowsAndCharts_AtEveryWidth(int width, int height)
    {
        using var temp = new TempFolder();
        var (window, session) = Open(temp, width, height);
        try
        {
            var view = Find<SpendingView>(window, "SpendingView");
            Assert.True(view.IsVisible);
            Assert.True(Find<FiltersView>(window, "FiltersView").IsVisible);
            var model = (SpendingViewModel)view.DataContext!;

            var box = Find<ComboBox>(view, "CategoryBox");
            Assert.Equal(model.Rows.Count, box.ItemCount);
            var row = view.GetVisualDescendants().OfType<CategorySpendingRowView>().First();
            Assert.True(row.Bounds.Height >= 30, $"a row is {row.Bounds.Height} high");

            var chart = view.GetVisualDescendants().OfType<MonthBarsChart>().Single();
            Assert.True(chart.Bounds.Width > 0 && chart.Bounds.Height >= 200, $"the chart is {chart.Bounds.Width}x{chart.Bounds.Height}");

            var categories = Find<Border>(view, "CategoriesPanel");
            var detail = Find<Border>(view, "DetailPanel");
            var categoriesEnd = categories.TranslatePoint(new Point(categories.Bounds.Width, categories.Bounds.Height), view)!.Value;
            var detailStart = detail.TranslatePoint(new Point(0, 0), view)!.Value;
            if (width < 1040)
                Assert.True(detailStart.Y >= categoriesEnd.Y, "the picked category does not sit under the table");
            else
                Assert.True(detailStart.X >= categoriesEnd.X, "the picked category does not sit next to the table");

            // A real pick in the box reaches the model.
            box.SelectedIndex = 1;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(model.Rows[1].Category, model.Selected!.Category);
            Assert.Contains(model.DetailTitle, view.GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text));

            // The twelve month amounts of a row are drawn.
            var rows = Find<StackPanel>(view, "YearTable").GetVisualDescendants().OfType<ItemsControl>().Single();
            var drawn = rows.GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text).ToList();
            Assert.Equal(model.YearRows.Count, drawn.Count(text => model.YearRows.Any(year => year.Name == text)));
            Assert.Contains(model.YearRows[^1].Total, drawn);

            // A refresh replaces the rows and keeps the pick.
            model.Refresh();
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(1, box.SelectedIndex);
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
            session.Dispose();
        }
    }

    [AvaloniaFact]
    public void SpendingRow_HasAnAutomationPeerThatCarriesItsName()
    {
        using var temp = new TempFolder();
        var (window, session) = Open(temp, 1920, 1080);
        try
        {
            var view = Find<SpendingView>(window, "SpendingView");
            var row = view.GetVisualDescendants().OfType<CategorySpendingRowView>().First();
            var data = (CategorySpendingRow)row.DataContext!;
            var border = row.GetVisualDescendants().OfType<Border>().First(item => item.Classes.Contains("row"));

            // A screen reader announces this name for the row, not the record's ToString.
            Assert.Equal($"{data.Name}, {data.Amount}, {data.Difference}", ControlAutomationPeer.CreatePeerForElement(border).GetName());
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
            session.Dispose();
        }
    }

    [AvaloniaFact]
    public void YearTable_ScrollsWithTheArrowKeys()
    {
        using var temp = new TempFolder();
        var (window, session) = Open(temp, 680, 800);
        try
        {
            var scroll = Find<ScrollViewer>(Find<SpendingView>(window, "SpendingView"), "YearScroll");
            Assert.True(scroll.Extent.Width > scroll.Viewport.Width, "the table is not cut off, so there is nothing to scroll");
            Assert.True(scroll.Focus(NavigationMethod.Tab));
            Dispatcher.UIThread.RunJobs();

            window.KeyPress(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null);
            Dispatcher.UIThread.RunJobs();
            var right = scroll.Offset.X;
            window.KeyPress(Key.Left, RawInputModifiers.None, PhysicalKey.ArrowLeft, null);
            Dispatcher.UIThread.RunJobs();

            Assert.True(right > 0, "the right arrow did not scroll");
            Assert.Equal(0, scroll.Offset.X);
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
            session.Dispose();
        }
    }

    // The longest texts of a row: a Dutch difference next to an amount in thousands.
    [AvaloniaTheory]
    [InlineData(1920, 1080)]
    [InlineData(1360, 800)]
    public void Overview_InDutch_TheAmountAndTheDifferenceOfARowDoNotTouch(int width, int height)
    {
        using var temp = new TempFolder();
        var (window, session) = Open(temp, width, height, Screen.Overview, Language.Dutch);
        try
        {
            var overview = Find<OverviewView>(window, "OverviewView");
            // Far more groceries than usual in the last full month: amounts in the ten thousands.
            var today = DateOnly.FromDateTime(DateTime.Today);
            session.Pay(session.ListAccounts()[0], new DateOnly(today.Year, today.Month, 1).AddMonths(-1), -1_234_500, Category.Groceries);
            ((OverviewViewModel)overview.DataContext!).Refresh();
            Dispatcher.UIThread.RunJobs();

            foreach (var row in overview.GetVisualDescendants().OfType<CategorySpendingRowView>())
            {
                var texts = row.GetVisualDescendants().OfType<TextBlock>().ToList();
                var amountEnd = texts[1].TranslatePoint(new Point(texts[1].Bounds.Width, 0), row)!.Value.X;
                var differenceStart = texts[2].TranslatePoint(new Point(0, 0), row)!.Value.X;
                Assert.True(differenceStart - amountEnd >= 4, $"'{texts[1].Text}' and '{texts[2].Text}' are {differenceStart - amountEnd:0} px apart");
                foreach (var block in texts.Skip(1))
                {
                    var needed = OverviewWindowTests.TextWidth(block);
                    Assert.True(block.Bounds.Width + 1 >= needed, $"'{block.Text}' needs {needed:0} px but has {block.Bounds.Width:0} px");
                }
            }
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
            session.Dispose();
        }
    }

    [AvaloniaFact]
    public void Overview_WithEveryCategory_FitsA1920x1080ScreenWithoutScrolling()
    {
        using var temp = new TempFolder();
        var (window, session) = Open(temp, 1920, 1080, Screen.Overview);
        try
        {
            var overview = Find<OverviewView>(window, "OverviewView");
            // The household's full account list: a third account and every value typed by hand.
            session.AddAccount(new Account { Iban = "Trade Republic", Currency = "EUR", Owner = AccountOwner.Me, Level = AccountLevel.Everything, Bank = Bank.TradeRepublic });
            foreach (var kind in Enum.GetValues<HandValueKind>())
            {
                session.SetHandValue(new HandValue(kind, AccountOwner.Both, DateOnly.FromDateTime(DateTime.Today), 41_200_000));
            }

            session.SetHandValue(new HandValue(HandValueKind.Investments, AccountOwner.Partner, DateOnly.FromDateTime(DateTime.Today), 1_000_000));
            ((OverviewViewModel)overview.DataContext!).Refresh();
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(7, ((OverviewViewModel)overview.DataContext!).Accounts.Count);
            Assert.Equal(12, ((OverviewViewModel)overview.DataContext!).SpendingRows.Count);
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

    [AvaloniaFact]
    public void MovedPanel_ShowsPerPlatformWhatWentOutAndCameBack()
    {
        using var temp = new TempFolder();
        var vault = new Vault(temp.PathTo("data"), new FakeKeyProtector());
        using var session = MemoryDatabase.Open();
        var account = session.AddAccount(1);
        var firstOfMonth = new DateOnly(DateTime.Today.Year, DateTime.Today.Month, 1);
        var lastFullMonth = firstOfMonth.AddMonths(-1);
        session.Pay(account, lastFullMonth.AddDays(4), 300_000, Category.Income);
        session.Pay(account, lastFullMonth.AddDays(5), -30_000, Category.Moved, "Indexfonds Voorbeeld");
        session.Pay(account, lastFullMonth.AddDays(6), -15_000, Category.Moved, "Cryptobeurs Voorbeeld");
        session.Pay(account, lastFullMonth.AddDays(7), 20_000, Category.Moved, "Cryptobeurs Voorbeeld");

        var window = new MainWindow(session, vault, Language.English, _ => { });
        try
        {
            window.Show();
            window.Width = 1920;
            window.Height = 1080;
            var main = (MainViewModel)window.DataContext!;
            main.Selected = main.Screens.Single(item => item.Screen == Screen.Spending);
            Dispatcher.UIThread.RunJobs();

            var view = Find<SpendingView>(window, "SpendingView");
            var panel = Find<Border>(view, "MovedPanel");
            Assert.True(panel.IsVisible);
            var drawn = panel.GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text).ToList();
            Assert.Contains("Moved, still yours", drawn);
            Assert.Contains("Indexfonds Voorbeeld", drawn);
            Assert.Contains("Cryptobeurs Voorbeeld", drawn);
            // Out and back stand next to each other, never subtracted.
            Assert.Contains(AmountText.Euros(20_000), drawn);
            Assert.Contains(AmountText.Euros(45_000), drawn);
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    private static (MainWindow Window, VaultSession Session) Open(TempFolder temp, int width, int height, Screen screen = Screen.Spending, Language language = Language.English)
    {
        var vault = new Vault(temp.PathTo("data"), new FakeKeyProtector());
        var session = MemoryDatabase.Open();
        var account = session.AddAccount(1);
        session.AddAccount(2, AccountOwner.Partner);
        var today = DateOnly.FromDateTime(DateTime.Today);
        var firstOfMonth = new DateOnly(today.Year, today.Month, 1);
        for (var back = 1; back <= 13; back++)
        {
            var date = firstOfMonth.AddMonths(-back);
            session.Pay(account, date, 400_000, Category.Income);
            session.Pay(account, date, -1_250);
            foreach (var category in Categories.All.Where(category => Categories.GroupOf(category) is not null))
            {
                session.Pay(account, date, -1_000 * (1 + (int)category), category);
            }
        }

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

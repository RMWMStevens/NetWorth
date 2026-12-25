using System.Globalization;
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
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

/// <summary>The Overview screen in the real window: the filters, the fit at both widths, the language switch.</summary>
public class OverviewWindowTests
{
    [AvaloniaFact]
    public void Overview_At1920x1080_FitsWithoutScrolling()
    {
        using var temp = new TempFolder();
        var (vault, session) = OpenWithData(temp);
        var window = new MainWindow(session, vault, Language.English, _ => { });
        try
        {
            window.Show();
            window.Width = 1920;
            window.Height = 1080;
            Dispatcher.UIThread.RunJobs();

            var overview = Find<OverviewView>(window, "OverviewView");
            Assert.True(overview.IsVisible);
            Assert.True(Find<FiltersView>(window, "FiltersView").IsVisible);
            var scroll = overview.GetVisualDescendants().OfType<ScrollViewer>().Single();
            Assert.True(
                scroll.Extent.Height <= scroll.Viewport.Height,
                $"the content is {scroll.Extent.Height} high in a viewport of {scroll.Viewport.Height}");
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    [AvaloniaFact]
    public void Overview_WithAMovedPayment_At1920x1080_StillFitsWithoutScrolling()
    {
        using var temp = new TempFolder();
        var (vault, session) = OpenWithData(temp);
        var account = session.FindAccount("NL00TEST0000000001", "EUR")!;
        var firstOfMonth = new DateOnly(DateTime.Today.Year, DateTime.Today.Month, 1);
        session.Pay(account, firstOfMonth.AddMonths(-1).AddDays(5), -45_000, Category.Moved, "Indexfonds Voorbeeld");

        var window = new MainWindow(session, vault, Language.English, _ => { });
        try
        {
            window.Show();
            window.Width = 1920;
            window.Height = 1080;
            Dispatcher.UIThread.RunJobs();

            var overview = Find<OverviewView>(window, "OverviewView");
            var scroll = overview.GetVisualDescendants().OfType<ScrollViewer>().Single();
            Assert.True(
                scroll.Extent.Height <= scroll.Viewport.Height,
                $"the content is {scroll.Extent.Height} high in a viewport of {scroll.Viewport.Height}");
            var drawn = overview.GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text).ToList();
            Assert.Contains(drawn, text => text is not null && text.StartsWith("Moved in ", StringComparison.Ordinal));
            Assert.Contains(AmountText.Euros(45_000), drawn);
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    [AvaloniaFact]
    public void Overview_WithMovedAppearingWhileOpen_LaysTheStripOutAgain()
    {
        using var temp = new TempFolder();
        var (vault, session) = OpenWithData(temp);
        var window = new MainWindow(session, vault, Language.English, _ => { });
        try
        {
            window.Show();
            window.Width = 1920;
            window.Height = 1080;
            Dispatcher.UIThread.RunJobs();

            var overview = Find<OverviewView>(window, "OverviewView");
            var model = (OverviewViewModel)overview.DataContext!;
            var strip = Find<UniformGrid>(overview, "Strip");
            var moved = Find<Border>(overview, "StripMoved");
            Assert.False(model.HasMoved);
            Assert.False(moved.IsVisible);

            // A Moved payment appears while the window is open.
            var account = session.FindAccount("NL00TEST0000000001", "EUR")!;
            var firstOfMonth = new DateOnly(DateTime.Today.Year, DateTime.Today.Month, 1);
            session.Pay(account, firstOfMonth.AddMonths(-1).AddDays(5), -45_000, Category.Moved, "Indexfonds Voorbeeld");
            model.Refresh();
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();

            Assert.True(model.HasMoved);
            Assert.True(moved.IsVisible);
            AssertStripCellsSitSideBySide(strip);

            // The payment loses its Moved category: the cell goes and no empty column stays.
            var payment = session.ListTransactions(account.Id).Single(transaction => transaction.CounterpartyName == "Indexfonds Voorbeeld");
            session.SetManualCategory(payment.Id, Category.Groceries);
            model.Refresh();
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();

            Assert.False(model.HasMoved);
            Assert.False(moved.IsVisible);
            AssertStripCellsSitSideBySide(strip);
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    // No two visible cells of the strip share a column: a cell that appears sits beside the others,
    // not on top of them, and no empty column is left behind.
    private static void AssertStripCellsSitSideBySide(UniformGrid strip)
    {
        var cells = strip.Children.OfType<Border>().Where(cell => cell.IsVisible).ToList();
        Assert.Equal(cells.Count, cells.Select(cell => cell.Bounds.X).Distinct().Count());
        Assert.All(cells, cell => Assert.True(cell.Bounds.Width > 0, "a strip cell has no width"));
    }

    [AvaloniaFact]
    public void Overview_At1360_StillWorksWithReadableControls()
    {
        using var temp = new TempFolder();
        var (vault, session) = OpenWithData(temp);
        var window = new MainWindow(session, vault, Language.English, _ => { });
        try
        {
            window.Show();
            window.Width = 1360;
            window.Height = 800;
            Dispatcher.UIThread.RunJobs();

            foreach (var name in new[] { "PersonBox", "AccountBox", "PeriodBox" })
            {
                var box = Find<ComboBox>(window, name);
                Assert.True(box.Bounds.Height >= 44, $"{name} is {box.Bounds.Height} high");
                Assert.True(box.Bounds.Width > 0, $"{name} has no width");
            }

            var overview = Find<OverviewView>(window, "OverviewView");
            var chart = overview.GetVisualDescendants().OfType<NetWorthChart>().Single();
            Assert.True(chart.Bounds.Width > 0 && chart.Bounds.Height >= 220, $"the chart is {chart.Bounds.Width}x{chart.Bounds.Height}");
            var drawn = overview.GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text).ToList();
            Assert.Contains(drawn, text => text is not null && text.Contains("Rabobank ··0001", StringComparison.Ordinal));
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    [AvaloniaTheory]
    [InlineData(1920, 1080)]
    [InlineData(1360, 800)]
    public void Overview_AndItsChart_RenderWithTheAccentLine(int width, int height)
    {
        using var temp = new TempFolder();
        var (vault, session) = OpenWithData(temp);
        var window = new MainWindow(session, vault, Language.English, _ => { });
        try
        {
            window.Show();
            window.Width = width;
            window.Height = height;
            Dispatcher.UIThread.RunJobs();

            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
            using var frame = window.CaptureRenderedFrame();
            Assert.NotNull(frame);

            // The chart must actually draw: the accent line leaves its colour inside the chart.
            var chart = Find<OverviewView>(window, "OverviewView").GetVisualDescendants().OfType<NetWorthChart>().Single();
            var origin = chart.TranslatePoint(new Point(0, 0), window);
            Assert.NotNull(origin);
            var pixels = FramePixels.Count(frame, new Rect(origin.Value, chart.Bounds.Size), FramePixels.AccentColor());
            Assert.True(pixels > 20, $"only {pixels} accent-coloured pixels inside the chart at {width}x{height}");
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    [AvaloniaFact]
    public void LanguageSwitch_ToDutch_ChangesTheOverviewTexts()
    {
        using var temp = new TempFolder();
        var (vault, session) = OpenWithData(temp);
        var window = new MainWindow(session, vault, Language.English, _ => { });
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();

            Find<ComboBox>(window, "LanguageBox").SelectedIndex = (int)Language.Dutch;
            Dispatcher.UIThread.RunJobs();

            var drawn = Find<OverviewView>(window, "OverviewView")
                .GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text).ToList();
            Assert.Contains("Vermogen", drawn);
            Assert.Contains("Rekeningen", drawn);
            Assert.Contains("Toon als tabel", drawn);
            Assert.DoesNotContain("Net worth", drawn);
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    [AvaloniaFact]
    public void Overview_At680_StacksTheAccountsAndNoCellIsNarrowerThanItsText()
    {
        using var temp = new TempFolder();
        var (vault, session) = OpenWithData(temp);
        var window = new MainWindow(session, vault, Language.Dutch, _ => { });
        try
        {
            window.Show();
            window.Width = 680;
            window.Height = 800;
            Dispatcher.UIThread.RunJobs();

            var overview = Find<OverviewView>(window, "OverviewView");
            var panels = overview.GetVisualDescendants().OfType<Border>().ToList();
            var chart = panels.Single(border => border.Name == "ChartPanel");
            var accounts = panels.Single(border => border.Name == "AccountsPanel");

            // The accounts panel sits below the chart, not next to it.
            var accountsTop = accounts.TranslatePoint(new Point(0, 0), overview)!.Value.Y;
            var chartBottom = chart.TranslatePoint(new Point(0, chart.Bounds.Height), overview)!.Value.Y;
            Assert.True(accountsTop >= chartBottom, $"the accounts panel starts at {accountsTop}, the chart ends at {chartBottom}");

            // No cell is narrower than its text.
            foreach (var block in accounts.GetVisualDescendants().OfType<TextBlock>().Where(block => block.IsVisible && !string.IsNullOrEmpty(block.Text)))
            {
                var needed = TextWidth(block);
                Assert.True(block.Bounds.Width + 1 >= needed, $"'{block.Text}' needs {needed:0} px but its cell has {block.Bounds.Width:0} px");
            }

            // The strip lays its cells out for the width: none of its visible numbers falls off
            // the window, and no unwrapped text is clipped.
            foreach (var block in Find<UniformGrid>(overview, "Strip").GetVisualDescendants().OfType<TextBlock>().Where(block => block.IsEffectivelyVisible))
            {
                var end = block.TranslatePoint(new Point(block.Bounds.Width, 0), overview)!.Value.X;
                Assert.True(end <= overview.Bounds.Width, $"'{block.Text}' ends at {end:0} px in a view of {overview.Bounds.Width:0} px");
                if (block.TextWrapping == TextWrapping.NoWrap)
                {
                    Assert.True(block.Bounds.Width + 1 >= TextWidth(block), $"'{block.Text}' is clipped");
                }
            }

            // The header and the rows share their column widths, so the columns line up.
            var rows = accounts.GetVisualDescendants().OfType<Grid>().Where(grid => grid.ColumnDefinitions.Count == 4).ToList();
            Assert.NotEmpty(rows);
            var first = rows[0].ColumnDefinitions.Select(column => column.ActualWidth).ToList();
            foreach (var grid in rows)
            {
                var widths = grid.ColumnDefinitions.Select(column => column.ActualWidth).ToList();
                for (var index = 0; index < first.Count; index++)
                {
                    Assert.True(Math.Abs(widths[index] - first[index]) < 0.5, $"column {index} is {widths[index]:0.0} px in one row and {first[index]:0.0} px in another");
                }
            }
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    [AvaloniaFact]
    public void Chart_HasAnImagePeerThatCarriesItsName()
    {
        using var temp = new TempFolder();
        var (vault, session) = OpenWithData(temp);
        var window = new MainWindow(session, vault, Language.English, _ => { });
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();

            var chart = Find<OverviewView>(window, "OverviewView").GetVisualDescendants().OfType<NetWorthChart>().Single();
            var peer = ControlAutomationPeer.CreatePeerForElement(chart);

            Assert.Equal(AutomationControlType.Image, peer.GetAutomationControlType());
            Assert.Equal("Net worth per month", peer.GetName());
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    [AvaloniaFact]
    public void TableButton_ShowsTheTableWithTheSameMonthsAsTheChart()
    {
        using var temp = new TempFolder();
        var (vault, session) = OpenWithData(temp);
        var window = new MainWindow(session, vault, Language.English, _ => { });
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();

            var overview = Find<OverviewView>(window, "OverviewView");
            var model = (OverviewViewModel)overview.DataContext!;
            Assert.False(model.IsTableVisible);
            Assert.NotEmpty(model.Months);

            // A real click on the button, not the view model's own method.
            var button = Find<Border>(overview, "ChartPanel").GetVisualDescendants().OfType<Button>().Single(item => Equals(item.Content, model.TableButtonText));
            var center = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), window);
            Assert.NotNull(center);
            window.MouseMove(center.Value, RawInputModifiers.None);
            window.MouseDown(center.Value, MouseButton.Left, RawInputModifiers.None);
            window.MouseUp(center.Value, MouseButton.Left, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();

            Assert.True(model.IsTableVisible);
            var table = Find<Border>(overview, "MonthTable");
            Assert.True(table.IsVisible);
            var labels = model.Months.Select(row => row.Month).ToList();
            var drawn = table.GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text).ToList();
            Assert.Equal(model.Months.Count, drawn.Count(text => text is not null && labels.Contains(text)));
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    private static T Find<T>(Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().First(control => control.Name == name);

    // The width the text needs without trimming, measured the way the chart measures its labels.
    internal static double TextWidth(TextBlock block)
    {
        var typeface = new Typeface(block.FontFamily, block.FontStyle, block.FontWeight, block.FontStretch);
        var text = new FormattedText(block.Text!, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, typeface, block.FontSize, Brushes.Black);
        return text.Width;
    }

    private static (Vault Vault, VaultSession Session) OpenWithData(TempFolder temp)
    {
        var vault = new Vault(temp.PathTo("data"), new FakeKeyProtector());
        var session = MemoryDatabase.Open();
        var csv = temp.PathTo("rabobank.csv");
        File.Copy(TestFiles.PathOf("rabobank.csv"), csv);
        new BankImporter().ImportFile(session, csv, new Dictionary<AccountKey, NewAccountChoice>());
        return (vault, session);
    }
}

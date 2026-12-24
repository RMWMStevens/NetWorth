using System.Globalization;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Styling;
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
            Assert.Contains(drawn, text => text is not null && text.Contains("NL00TEST0000000001", StringComparison.Ordinal));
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
            var pixels = CountPixels(frame, new Rect(origin.Value, chart.Bounds.Size), AccentColor());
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
            Assert.True(accounts.Bounds.Top >= chart.Bounds.Bottom, $"the accounts panel starts at {accounts.Bounds.Top}, the chart ends at {chart.Bounds.Bottom}");

            // No cell is narrower than its text.
            foreach (var block in accounts.GetVisualDescendants().OfType<TextBlock>().Where(block => block.IsVisible && !string.IsNullOrEmpty(block.Text)))
            {
                var needed = TextWidth(block);
                Assert.True(block.Bounds.Width + 1 >= needed, $"'{block.Text}' needs {needed:0} px but its cell has {block.Bounds.Width:0} px");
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
            var button = overview.GetVisualDescendants().OfType<Button>().Single(item => Equals(item.Content, model.TableButtonText));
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
    private static double TextWidth(TextBlock block)
    {
        var typeface = new Typeface(block.FontFamily, block.FontStyle, block.FontWeight, block.FontStretch);
        var text = new FormattedText(block.Text!, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, typeface, block.FontSize, Brushes.Black);
        return text.Width;
    }

    private static Color AccentColor()
    {
        Assert.True(Application.Current!.TryGetResource("Accent", ThemeVariant.Dark, out var value));
        return ((ISolidColorBrush)value!).Color;
    }

    // The number of pixels inside the area (in dip, scaled to the frame) that carry the colour.
    private static int CountPixels(Bitmap frame, Rect area, Color color)
    {
        using var copy = new WriteableBitmap(frame.PixelSize, frame.Dpi, PixelFormat.Bgra8888, AlphaFormat.Premul);
        using var locked = copy.Lock();
        frame.CopyPixels(locked);
        var bytes = new byte[locked.RowBytes * locked.Size.Height];
        Marshal.Copy(locked.Address, bytes, 0, bytes.Length);
        var scale = frame.Dpi.X / 96.0;
        var count = 0;
        for (var y = (int)(area.Y * scale); y < Math.Min((int)Math.Ceiling(area.Bottom * scale), locked.Size.Height); y++)
        {
            for (var x = (int)(area.X * scale); x < Math.Min((int)Math.Ceiling(area.Right * scale), locked.Size.Width); x++)
            {
                var offset = (y * locked.RowBytes) + (x * 4);
                if (bytes[offset + 3] > 200
                    && Math.Abs(bytes[offset + 2] - color.R) <= 3
                    && Math.Abs(bytes[offset + 1] - color.G) <= 3
                    && Math.Abs(bytes[offset] - color.B) <= 3)
                {
                    count++;
                }
            }
        }

        return count;
    }

    private static (Vault Vault, VaultSession Session) OpenWithData(TempFolder temp)
    {
        var vault = new Vault(temp.PathTo("data"), new FakeKeyProtector());
        vault.Create(RecoveryKey.Generate());
        var session = vault.OpenWithWindowsKey();
        var csv = temp.PathTo("rabobank.csv");
        File.Copy(TestFiles.PathOf("rabobank.csv"), csv);
        new RabobankImporter().ImportFile(session, csv, new Dictionary<AccountKey, NewAccountChoice>());
        return (vault, session);
    }
}

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using NetWorth.App;
using NetWorth.DAL;
using NetWorth.Lib;

namespace NetWorth.Tests;

/// <summary>How things look: a check box text in the middle of its box, and the rules of the tables on every screen.</summary>
public sealed class LookTests
{
    [AvaloniaFact]
    public void CheckBox_Text_SitsInTheMiddleOfItsBox()
    {
        using var temp = new TempFolder();
        var vault = FileVault.At(temp.PathTo("data"), new FakeKeyProtector());
        var window = new VaultWindow(vault, Texts.For(Language.English), VaultMode.FirstRun);
        window.Show();
        ((VaultViewModel)window.DataContext!).Create();
        Dispatcher.UIThread.RunJobs();

        var check = window.GetVisualDescendants().OfType<CheckBox>().Single();
        var box = check.GetVisualDescendants().OfType<Border>().Single(border => border.Name == "NormalRectangle");
        var text = check.GetVisualDescendants().OfType<AccessText>().Single();
        double Middle(Visual visual) => visual.TranslatePoint(new Point(0, visual.Bounds.Height / 2), check)!.Value.Y;
        Assert.True(Math.Abs(Middle(box) - Middle(text)) <= 1, $"the box's middle is at {Middle(box)}, the text's at {Middle(text)}");

        window.Close();
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaTheory]
    [InlineData(Language.English)]
    [InlineData(Language.Dutch)]
    public void Tables_At1920_KeepTheRules(Language language)
    {
        using var temp = new TempFolder();
        var vault = new Vault(temp.PathTo("data"), new FakeKeyProtector());
        using var session = MemoryDatabase.Open();
        Fill(session);
        var window = new MainWindow(session, vault, language, _ => { });
        try
        {
            window.Show();
            window.Width = 1920;
            window.Height = 1080;
            var main = (MainViewModel)window.DataContext!;
            // Import shows its table only after a pick, so pick a file.
            var import = (ImportViewModel)window.FindControl<ImportView>("ImportView")!.DataContext!;
            var csv = temp.PathTo("rabobank.csv");
            File.Copy(TestFiles.PathOf("rabobank.csv"), csv);
            import.UseFiles([csv]);
            foreach (var screen in Enum.GetValues<Screen>())
            {
                main.Selected = main.Screens.Single(item => item.Screen == screen);
                Dispatcher.UIThread.RunJobs();
                var view = window.FindControl<Control>($"{screen}View")!;
                ShowTables(view);
                AssertTableRules(view, screen);
            }
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    // The bars of the Overview spending list share one set of columns, so every bar starts at the
    // same edge and has the same width, whatever the length of its row's texts.
    [AvaloniaTheory]
    [InlineData(Language.English)]
    [InlineData(Language.Dutch)]
    public void Overview_SpendingBars_HaveTheSameLeftEdgeAndWidth(Language language)
    {
        using var temp = new TempFolder();
        var vault = new Vault(temp.PathTo("data"), new FakeKeyProtector());
        using var session = MemoryDatabase.Open();
        Fill(session);
        var window = new MainWindow(session, vault, language, _ => { });
        try
        {
            window.Show();
            window.Width = 1920;
            window.Height = 1080;
            var main = (MainViewModel)window.DataContext!;
            main.Selected = main.Screens.Single(item => item.Screen == Screen.Overview);
            Dispatcher.UIThread.RunJobs();
            var view = window.FindControl<Control>("OverviewView")!;
            var bars = view.GetVisualDescendants().OfType<ShareBar>().Where(bar => bar.IsEffectivelyVisible).ToList();
            Assert.True(bars.Count > 1, $"only {bars.Count} bars in the spending list");
            var first = bars[0];
            var left = first.TranslatePoint(default, view)!.Value.X;
            foreach (var bar in bars.Skip(1))
            {
                var at = bar.TranslatePoint(default, view)!.Value.X;
                Assert.True(Math.Abs(at - left) <= 0.5 && Math.Abs(bar.Bounds.Width - first.Bounds.Width) <= 0.5,
                    $"a bar starts at {at:0} px and is {bar.Bounds.Width:0} px wide, the first at {left:0} px and {first.Bounds.Width:0} px");
            }
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    // At the width the app opens at, the account column shows a default name in full: its last
    // digits are what tells unnamed accounts apart.
    [AvaloniaTheory]
    [InlineData(Language.English)]
    [InlineData(Language.Dutch)]
    public void Transactions_At1360_DefaultAccountNamesAreNotCut(Language language)
    {
        using var temp = new TempFolder();
        var vault = new Vault(temp.PathTo("data"), new FakeKeyProtector());
        using var session = MemoryDatabase.Open();
        Fill(session);
        var window = new MainWindow(session, vault, language, _ => { });
        try
        {
            window.Show();
            window.Width = 1360;
            window.Height = 850;
            var main = (MainViewModel)window.DataContext!;
            main.Selected = main.Screens.Single(item => item.Screen == Screen.Transactions);
            Dispatcher.UIThread.RunJobs();
            var view = window.FindControl<Control>("TransactionsView")!;
            var rows = view.GetVisualDescendants().OfType<Border>()
                .Where(border => border.Classes.Contains("row") && border.IsEffectivelyVisible
                    && border.GetVisualAncestors().OfType<ListBox>().Any(list => list.Name == "PaymentList"))
                .ToList();
            Assert.True(rows.Count > 0, "no rows in the payment list");
            foreach (var row in rows)
            {
                var account = row.GetVisualDescendants().OfType<TextBlock>().First(block => Grid.GetColumn(block) == 2);
                Assert.False(account.TextLayout.TextLines.Any(line => line.HasCollapsed), $"'{account.Text}' is cut in {account.Bounds.Width:0} px");
                var needed = OverviewWindowTests.TextWidth(account) + account.Padding.Left + account.Padding.Right;
                Assert.True(account.Bounds.Width + 1 >= needed, $"'{account.Text}' needs {needed:0} px and has {account.Bounds.Width:0} px");
            }
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    // The tables behind a button.
    private static void ShowTables(Control view)
    {
        switch (view.DataContext)
        {
            case OverviewViewModel overview:
                overview.ToggleTable();
                overview.ToggleFlowTable();
                overview.ToggleForecastTable();
                break;
            case SpendingViewModel spending:
                spending.ToggleTable();
                break;
        }

        Dispatcher.UIThread.RunJobs();
    }

    private static void AssertTableRules(Control view, Screen screen)
    {
        var rows = view.GetVisualDescendants().OfType<Border>()
            .Where(border => border.Classes.Contains("row") && border.IsEffectivelyVisible)
            .ToList();
        // A row outside a list of items holds the column names.
        var headings = rows.Where(row => !row.GetVisualAncestors().OfType<ItemsControl>().Any()).ToList();
        Assert.True(headings.Count > 0 && rows.Count > headings.Count, $"{screen} has {headings.Count} heading rows and {rows.Count - headings.Count} other rows");
        Assert.All(headings.SelectMany(row => row.GetVisualDescendants().OfType<TextBlock>()), block =>
            Assert.True(block.FontWeight == FontWeight.SemiBold, $"{screen}: heading '{block.Text}' is {block.FontWeight}"));

        foreach (var row in rows)
        {
            var texts = string.Join(", ", row.GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text));
            Assert.True(row.Bounds.Height == 30, $"{screen}: the row '{texts}' is {row.Bounds.Height} high");
            Assert.Equal(1, row.BorderThickness.Bottom);
            if (row.Child is Grid grid)
            {
                Assert.True(grid.ColumnSpacing >= 12, $"{screen}: the columns of '{texts}' are {grid.ColumnSpacing} apart");
            }
        }

        // A heading row above a list starts and ends where the list's rows do.
        foreach (var heading in headings)
        {
            var list = heading.GetVisualParent()?.GetVisualChildren().OfType<ListBox>().FirstOrDefault();
            var row = list?.GetVisualDescendants().OfType<Border>().FirstOrDefault(border => border.Classes.Contains("row"));
            if (heading.Child is Grid above && row?.Child is Grid below)
            {
                var left = (Heading: above.TranslatePoint(default, view)!.Value.X, Row: below.TranslatePoint(default, view)!.Value.X);
                Assert.True(Math.Abs(left.Heading - left.Row) <= 0.5 && Math.Abs(above.Bounds.Width - below.Bounds.Width) <= 0.5,
                    $"{screen}: the headings start at {left.Heading} and are {above.Bounds.Width} wide, the rows at {left.Row} and {below.Bounds.Width}");
            }
        }

        foreach (var list in view.GetVisualDescendants().OfType<ListBox>().Where(list => list.IsEffectivelyVisible))
        {
            Assert.True(list.Background is ISolidColorBrush { Color.A: 0 }, $"{screen}: {list.Name} has its own background");
        }

        foreach (var block in view.GetVisualDescendants().OfType<TextBlock>().Where(block => block.IsEffectivelyVisible && !string.IsNullOrEmpty(block.Text)))
        {
            Assert.False(block.TextLayout.TextLines.Any(line => line.HasCollapsed), $"{screen}: '{block.Text}' is cut in {block.Bounds.Width} px");
            if (block.TextWrapping == TextWrapping.NoWrap)
            {
                var needed = OverviewWindowTests.TextWidth(block) + block.Padding.Left + block.Padding.Right;
                Assert.True(block.Bounds.Width + 1 >= needed, $"{screen}: '{block.Text}' needs {needed:0} px and has {block.Bounds.Width:0} px");
            }
        }
    }

    // A household with a joint account, two own accounts, the longest category name, moved money,
    // a suggestion and a typed value, so every table has rows.
    internal static void Fill(VaultSession session)
    {
        var joint = session.AddAccount(1, AccountOwner.Both);
        var mine = session.AddAccount(2);
        var partner = session.AddAccount(3, AccountOwner.Partner);
        var today = DateOnly.FromDateTime(DateTime.Today);
        var thisMonth = new DateOnly(today.Year, today.Month, 1);
        for (var back = 14; back >= 1; back--)
        {
            var month = thisMonth.AddMonths(-back);
            session.Pay(mine, month, 300_000, Category.Income, "Werkgever Voorbeeld");
            session.Pay(partner, month, 250_000, Category.Income, "Werkgever Fictie");
            session.Pay(mine, month.AddDays(1), -100_000, Category.OwnTransfer, "Eigen rekening Voorbeeld", joint.Iban);
            session.Pay(partner, month.AddDays(1), -90_000, Category.OwnTransfer, "Eigen rekening Voorbeeld", joint.Iban);
            session.Pay(joint, month.AddDays(1), 100_000, Category.OwnTransfer, "Eigen rekening Voorbeeld", mine.Iban);
            session.Pay(joint, month.AddDays(1), 90_000, Category.OwnTransfer, "Eigen rekening Voorbeeld", partner.Iban);
            session.Pay(joint, month.AddDays(3), -4_750, Category.Phone, "Glasvezel Voorbeeld");
            session.Pay(joint, month.AddDays(5), -21_340, Category.Groceries, "Supermarkt Voorbeeld");
            session.Pay(mine, month.AddDays(7), -5_453, Category.Leisure, "Pizzeria Voorbeeld");
            session.Pay(mine, month.AddDays(9), -20_000, Category.Moved, "Indexfonds Voorbeeld");
        }

        session.Pay(mine, thisMonth.AddMonths(-1).AddDays(12), -2_350, payee: "Pizzeria Nieuw");
        session.SetHandValue(new HandValue(HandValueKind.Investments, AccountOwner.Me, thisMonth.AddMonths(-14), 986_200));
        // An own account without payments: its row carries the longest text of that table.
        session.AddOwnIban(new OwnIban(FakeData.Account(21), "Spaargeld elders", AccountOwner.Me));
    }

    // R7.1: a note stands in the first panel, not loose above the panels.
    [AvaloniaTheory]
    [InlineData(Screen.Spending)]
    [InlineData(Screen.FixedCosts)]
    [InlineData(Screen.SharedAccount)]
    public void Notes_StandInsidePanels(Screen screen)
    {
        using var temp = new TempFolder();
        var vault = new Vault(temp.PathTo("data"), new FakeKeyProtector());
        using var session = MemoryDatabase.Open();
        Fill(session);
        var window = new MainWindow(session, vault, Language.English, _ => { });
        try
        {
            window.Show();
            window.Width = 1920;
            window.Height = 1080;
            var main = (MainViewModel)window.DataContext!;
            main.Selected = main.Screens.Single(item => item.Screen == screen);
            Dispatcher.UIThread.RunJobs();
            var view = window.FindControl<Control>($"{screen}View")!;
            foreach (var block in view.GetVisualDescendants().OfType<TextBlock>().Where(block => block.IsEffectivelyVisible && !string.IsNullOrEmpty(block.Text)))
            {
                Assert.True(block.GetVisualAncestors().OfType<Border>().Any(border => border.Classes.Contains("panel")), $"{screen}: \"{block.Text}\" stands outside a panel");
            }
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    // R7.3: a warning about losing data has the warn class.
    [AvaloniaFact]
    public void DataLossWarnings_HaveTheWarnClass()
    {
        var texts = Texts.For(Language.English);
        using var temp = new TempFolder();
        var vault = FileVault.At(temp.PathTo("setup"), new FakeKeyProtector());

        var restore = new VaultWindow(vault, texts, VaultMode.Restore);
        restore.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.Contains("warn", restore.GetVisualDescendants().OfType<TextBlock>().First(block => block.Text == texts.RestoreWarning).Classes);
        restore.Close();

        var first = new VaultWindow(vault, texts, VaultMode.FirstRun);
        first.Show();
        Dispatcher.UIThread.RunJobs();
        ((VaultViewModel)first.DataContext!).Create();
        Dispatcher.UIThread.RunJobs();
        Assert.Contains("warn", first.GetVisualDescendants().OfType<TextBlock>().First(block => block.Text == texts.RecoveryKeyLoss).Classes);
        first.Close();
        Dispatcher.UIThread.RunJobs();

        using var session = MemoryDatabase.Open();
        Fill(session);
        var window = new MainWindow(session, new Vault(temp.PathTo("data"), new FakeKeyProtector()), Language.English, _ => { });
        try
        {
            window.Show();
            window.Width = 1920;
            window.Height = 1080;
            var main = (MainViewModel)window.DataContext!;
            main.Selected = main.Screens.Single(item => item.Screen == Screen.Household);
            Dispatcher.UIThread.RunJobs();
            var household = (HouseholdViewModel)window.FindControl<HouseholdView>("HouseholdView")!.DataContext!;
            household.LevelIndex = (int)AccountLevel.BalancesOnly;
            Dispatcher.UIThread.RunJobs();
            var view = window.FindControl<HouseholdView>("HouseholdView")!;
            var note = view.GetVisualDescendants().OfType<TextBlock>().First(block => block.Name == "NoteText");
            Assert.Equal(texts.LevelStricterNote, note.Text);
            Assert.Contains("warn", note.Classes);
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }
}

using System.Globalization;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Data.Sqlite;
using NetWorth.App;
using NetWorth.DAL;
using NetWorth.Lib;

namespace NetWorth.Tests;

/// <summary>What holds on every screen of the real window: hidden amounts, the chosen names, and texts in the middle.</summary>
public sealed partial class EveryScreenTests
{
    [GeneratedRegex(@"€\s?-?\d")]
    private static partial Regex Amount();

    [GeneratedRegex(@"\b(Me|Partner)\b")]
    private static partial Regex DefaultName();

    [AvaloniaFact]
    public void HideAmounts_HidesEveryAmountOnEveryScreen_AlsoAfterARestart()
    {
        using var temp = new TempFolder();
        var vault = new Vault(temp.PathTo("data"), new FakeKeyProtector());
        using var session = MemoryDatabase.Open();
        LookTests.Fill(session);
        try
        {
            // Closing a window closes the database, so the first stays open for the second.
            using var first = new Screens(session, vault, Language.English);
            Assert.Contains(first.TextsPerScreen(), text => Amount().IsMatch(text.Text));

            first.Window.FindControl<Button>("HideAmountsButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();

            Assert.All(first.TextsPerScreen(), text => Assert.False(Amount().IsMatch(text.Text), $"{text.Screen}: {text.Text}"));

            // A window that starts reads the switch from the database.
            AmountText.Hidden = false;
            using var second = new Screens(session, vault, Language.English);
            var texts = second.TextsPerScreen();
            Assert.Contains(texts, text => text.Text.Contains("€ •••", StringComparison.Ordinal));
            Assert.All(texts, text => Assert.False(Amount().IsMatch(text.Text), $"{text.Screen}: {text.Text}"));
        }
        finally
        {
            AmountText.Hidden = false;
        }
    }

    [AvaloniaFact]
    public void ChosenNames_ReplaceMeAndPartnerAndTheAccountNumbers()
    {
        using var temp = new TempFolder();
        var vault = new Vault(temp.PathTo("data"), new FakeKeyProtector());
        using var session = MemoryDatabase.Open();
        LookTests.Fill(session);
        session.SetMetaValue(SettingKeys.MyName, "Alex");
        session.SetMetaValue(SettingKeys.PartnerName, "Sam");
        foreach (var (account, name) in session.ListAccounts().Zip(["Huishouden", "Dagelijks", "Vakantie"]))
        {
            account.Name = name;
            session.UpdateAccount(account);
        }

        using var screens = new Screens(session, vault, Language.English);
        var texts = screens.TextsPerScreen();

        Assert.All(texts, text => Assert.False(DefaultName().IsMatch(text.Text), $"{text.Screen}: {text.Text}"));
        Assert.All(texts, text => Assert.DoesNotContain("Rabobank ··", text.Text, StringComparison.Ordinal));
        // An IBAN shows only under Household (and for a new account at import).
        Assert.All(texts.Where(text => text.Screen != Screen.Household), text =>
            Assert.False(text.Text.Contains("NL00", StringComparison.Ordinal), $"{text.Screen}: {text.Text}"));
        foreach (var expected in new[] { "Alex", "Sam", "Huishouden", "Dagelijks" })
        {
            Assert.Contains(texts, text => text.Text.Contains(expected, StringComparison.Ordinal));
        }
    }

    [AvaloniaTheory]
    [InlineData(Language.English)]
    [InlineData(Language.Dutch)]
    public void Controls_HaveTheirTextInTheMiddle_AndALabelStartsWhereItsFieldStarts(Language language)
    {
        using var temp = new TempFolder();
        var vault = new Vault(temp.PathTo("data"), new FakeKeyProtector());
        using var session = MemoryDatabase.Open();
        LookTests.Fill(session);
        using var screens = new Screens(session, vault, language);
        var measured = 0;

        screens.OnEach(screen =>
        {
            foreach (var control in screens.Window.GetVisualDescendants().OfType<Control>().Where(IsMeasured))
            {
                Visual? text = control.GetVisualDescendants().OfType<Visual>().FirstOrDefault(visual => visual.IsEffectivelyVisible
                    && visual is TextBlock { Text.Length: > 0 } or TextPresenter { Text.Length: > 0 });
                if (text is null)
                {
                    continue;
                }

                var middle = text.TranslatePoint(new Point(0, text.Bounds.Height / 2), control)!.Value.Y;
                Assert.True(Math.Abs(middle - (control.Bounds.Height / 2)) <= 1, $"{screen}: {control.GetType().Name} {control.Name}: text middle {middle}, control {control.Bounds.Height}");
                measured++;
            }

            foreach (var label in screens.Window.GetVisualDescendants().OfType<Label>().Where(label => label.IsEffectivelyVisible))
            {
                if (label.Target is Control field && Top(field) >= Top(label) + label.Bounds.Height)
                {
                    var left = (Label: label.TranslatePoint(default, screens.Window)!.Value.X, Field: field.TranslatePoint(default, screens.Window)!.Value.X);
                    Assert.True(Math.Abs(left.Label - left.Field) <= 0.5, $"{screen}: label '{label.Content}' starts at {left.Label}, its field at {left.Field}");
                    measured++;
                }
            }
        });

        Assert.True(measured > 20, $"only {measured} controls measured");

        double Top(Visual visual) => visual.TranslatePoint(default, screens.Window)!.Value.Y;
    }

    // 1360 wide, and 960 by 540: a full screen of 1920 by 1080 at 200% zoom. A picked person shows
    // a note in the bar.
    [AvaloniaTheory]
    [InlineData(1920, 1080, Language.Dutch, 0)]
    [InlineData(1920, 1080, Language.Dutch, 1)]
    [InlineData(1440, 900, Language.Dutch, 1)]
    [InlineData(1360, 850, Language.Dutch, 0)]
    [InlineData(1360, 850, Language.Dutch, 1)]
    [InlineData(1360, 850, Language.English, 1)]
    [InlineData(960, 540, Language.Dutch, 0)]
    public void TopBar_KeepsItsHeightAndStaysInTheWindow_WithFiltersOnlyWhereTheyWork(int width, int height, Language language, int person)
    {
        using var temp = new TempFolder();
        var vault = new Vault(temp.PathTo("data"), new FakeKeyProtector());
        using var session = MemoryDatabase.Open();
        LookTests.Fill(session);
        using var screens = new Screens(session, vault, language);
        screens.Window.Width = width;
        screens.Window.Height = height;
        var heights = new Dictionary<Screen, double>();
        ((FiltersViewModel)screens.Window.FindControl<FiltersView>("FiltersView")!.DataContext!).PersonIndex = person;

        screens.OnEach(screen =>
        {
            var filters = screens.Window.FindControl<FiltersView>("FiltersView")!;
            var withFilters = screen is not (Screen.Import or Screen.Household);
            Assert.Equal(withFilters, filters.IsVisible);
            var bar = filters.FindAncestorOfType<Border>()!;
            heights[screen] = bar.Bounds.Height;

            var controls = bar.GetVisualDescendants().OfType<Control>()
                .Where(control => control.IsEffectivelyVisible && control.TemplatedParent is null && control is Button or ComboBox)
                .ToList();
            Assert.Equal(withFilters ? 6 : 2, controls.Count);
            foreach (var control in controls)
            {
                var right = control.TranslatePoint(new Point(control.Bounds.Width, 0), screens.Window)!.Value.X;
                Assert.True(right <= width, $"{screen}: {control.Name} ends at {right} of {width}");
                Assert.True(control.Bounds.Height >= 44, $"{screen}: {control.Name} is {control.Bounds.Height} high");
                Assert.False(string.IsNullOrEmpty(ControlAutomationPeer.CreatePeerForElement(control).GetName()), $"{screen}: {control.Name} has no name");
            }
        });

        // In the two narrow rows of 960 the bar is higher than one row.
        var barHeight = Assert.Single(heights.Values.Distinct());
        if (width > 960)
        {
            Assert.Equal(87, barHeight);
        }
    }

    [AvaloniaFact]
    public void HideAmounts_KeepsWhatIsTypedOrPickedButNotSaved()
    {
        using var temp = new TempFolder();
        var vault = new Vault(temp.PathTo("data"), new FakeKeyProtector());
        using var session = MemoryDatabase.Open();
        LookTests.Fill(session);
        try
        {
            using var screens = new Screens(session, vault, Language.English);
            var household = screens.Open<HouseholdView, HouseholdViewModel>(Screen.Household);
            household.MyName = "Alex";
            household.Name = "Dagelijks";

            screens.Click("HideAmountsButton");

            Assert.Equal(("Alex", "Dagelijks"), (household.MyName, household.Name));

            var transactions = screens.Open<TransactionsView, TransactionsViewModel>(Screen.Transactions);
            transactions.Selected = transactions.Rows[0];
            transactions.CategoryIndex = transactions.CategoryIndex == 1 ? 2 : 1;
            transactions.KeywordText = "typed words";
            var picked = transactions.CategoryIndex;

            screens.Click("HideAmountsButton");

            Assert.Equal((picked, "typed words"), (transactions.CategoryIndex, transactions.KeywordText));
        }
        finally
        {
            AmountText.Hidden = false;
        }
    }

    [AvaloniaFact]
    public void DamagedSettings_HideTheAmounts()
    {
        using var temp = new TempFolder();
        var vault = new Vault(temp.PathTo("data"), new FakeKeyProtector());
        var filled = MemoryDatabase.Open();
        LookTests.Fill(filled);
        // The switch has a row, so reading it reaches the damaged page.
        filled.SetMetaValue(SettingKeys.HideAmounts, "true");
        using var session = MemoryDatabase.DamageTable(filled, "MetaValues");
        try
        {
            using var screens = new Screens(session, vault, Language.English);

            var texts = screens.TextsPerScreen();

            Assert.True(AmountText.Hidden);
            Assert.All(texts, text => Assert.False(Amount().IsMatch(text.Text), $"{text.Screen}: {text.Text}"));
        }
        finally
        {
            AmountText.Hidden = false;
        }
    }

    [AvaloniaFact]
    public void SavedNames_ReachEveryScreen_AndABlankOneBringsTheUsualWordBack()
    {
        using var temp = new TempFolder();
        var vault = new Vault(temp.PathTo("data"), new FakeKeyProtector());
        using var session = MemoryDatabase.Open();
        LookTests.Fill(session);
        using var screens = new Screens(session, vault, Language.English);
        var household = screens.Open<HouseholdView, HouseholdViewModel>(Screen.Household);
        household.MyName = " Alex ";
        household.PartnerName = "Sam";

        screens.Click("HouseholdView", "SaveNamesButton");

        Assert.Equal("Alex", session.FindMetaValue(SettingKeys.MyName)!.Value);
        Assert.Equal("Sam", session.FindMetaValue(SettingKeys.PartnerName)!.Value);
        Assert.All(screens.TextsPerScreen(), text => Assert.False(DefaultName().IsMatch(text.Text), $"{text.Screen}: {text.Text}"));

        household = screens.Open<HouseholdView, HouseholdViewModel>(Screen.Household);
        household.MyName = "  ";
        screens.Click("HouseholdView", "SaveNamesButton");

        Assert.Null(session.FindMetaValue(SettingKeys.MyName));
        Assert.Equal("", household.MyName);
        Assert.Contains(screens.TextsPerScreen(), text => text.Text == "Me");
    }

    [AvaloniaFact]
    public void Backup_SavesItsDate_AlsoInTheCopy_AndAFailedOneKeepsTheOldDate()
    {
        using var temp = new TempFolder();
        var vault = FileVault.At(temp.PathTo("data"), new FakeKeyProtector());
        var recoveryKey = RecoveryKey.Generate();
        vault.Create(recoveryKey);
        var session = vault.OpenWithWindowsKey();
        session.SetMetaValue(SettingKeys.LastBackup, "2020-01-31");
        using var screens = new Screens(session, vault, Language.English);
        var household = screens.Open<HouseholdView, HouseholdViewModel>(Screen.Household);

        temp.Write("a-file", "not a folder");
        Assert.ThrowsAny<Exception>(() => screens.Window.BackUp(vault, temp.PathTo("a-file")));
        Assert.Equal("2020-01-31", session.FindMetaValue(SettingKeys.LastBackup)!.Value);

        var (path, dateError) = screens.Window.BackUp(vault, temp.PathTo("backups"));
        household.ReadLastBackup();

        Assert.Null(dateError);
        var (message, isError) = screens.Window.BackupMessage(path, dateError);
        Assert.False(isError);
        Assert.Equal($"{Texts.For(Language.English).BackupDone}\n{path}", message);
        var today = DateTime.Now;
        Assert.Contains(today.ToString("d MMMM yyyy", CultureInfo.CurrentCulture), household.LastBackupText, StringComparison.Ordinal);
        var newPc = FileVault.At(temp.PathTo("new-pc"), new FakeKeyProtector());
        newPc.Restore(path, recoveryKey);
        using var restored = newPc.OpenWithWindowsKey();
        Assert.Equal(today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), restored.FindMetaValue(SettingKeys.LastBackup)!.Value);
    }

    [AvaloniaFact]
    public void Backup_ShowsItsOwnError_AlsoWhenTheOldDateCannotBePutBack()
    {
        using var temp = new TempFolder();
        var vault = FileVault.At(temp.PathTo("data"), new FakeKeyProtector());
        vault.Create(RecoveryKey.Generate());
        var session = vault.OpenWithWindowsKey();
        session.SetMetaValue(SettingKeys.LastBackup, "2020-01-31");
        using (var command = session.Connection.CreateCommand())
        {
            command.CommandText =
                "CREATE TRIGGER KeepNewDate BEFORE UPDATE ON MetaValues WHEN NEW.Value = '2020-01-31' BEGIN SELECT RAISE(ABORT, 'no'); END";
            command.ExecuteNonQuery();
        }

        using var screens = new Screens(session, vault, Language.English);
        temp.Write("a-file", "not a folder");

        var error = Assert.ThrowsAny<Exception>(() => screens.Window.BackUp(vault, temp.PathTo("a-file")));

        Assert.IsNotType<SqliteException>(error);
        Assert.NotEqual("2020-01-31", session.FindMetaValue(SettingKeys.LastBackup)!.Value);
    }

    [AvaloniaFact]
    public void Backup_IsMade_AlsoWhenTheDateCannotBeSaved()
    {
        using var temp = new TempFolder();
        var vault = FileVault.At(temp.PathTo("data"), new FakeKeyProtector());
        vault.Create(RecoveryKey.Generate());
        var damaged = MemoryDatabase.DamageTable(MemoryDatabase.Open(), "MetaValues");
        try
        {
            using var screens = new Screens(damaged, vault, Language.English);

            var (path, dateError) = screens.Window.BackUp(vault, temp.PathTo("backups"));

            Assert.True(File.Exists(path));
            Assert.NotNull(dateError);

            // The date not saving makes the message an error, so MessageWindow shows it in red.
            var (message, isError) = screens.Window.BackupMessage(path, dateError);
            Assert.True(isError);
            Assert.Contains(Texts.For(Language.English).BackupDateNotSaved, message, StringComparison.Ordinal);
        }
        finally
        {
            AmountText.Hidden = false;
        }
    }

    [AvaloniaFact]
    public void AccountsTable_ScrollsByTheArrowKeys_InANarrowWindow()
    {
        using var temp = new TempFolder();
        var vault = new Vault(temp.PathTo("data"), new FakeKeyProtector());
        using var session = MemoryDatabase.Open();
        LookTests.Fill(session);
        using var screens = new Screens(session, vault, Language.English);
        screens.Window.Width = 960;
        screens.Window.Height = 540;
        screens.Open<HouseholdView, HouseholdViewModel>(Screen.Household);
        var scroll = screens.Window.FindControl<HouseholdView>("HouseholdView")!.FindControl<ScrollViewer>("AccountScroll")!;
        Assert.True(scroll.Focusable);
        Assert.True(scroll.Extent.Width > scroll.Viewport.Width, "the table fits, so there is nothing to scroll");

        scroll.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Right });
        Dispatcher.UIThread.RunJobs();

        Assert.True(scroll.Offset.X > 0);
    }

    [AvaloniaFact]
    public void Placeholders_HaveTheMutedColourInFull_AndPanelTitlesAreHeadings()
    {
        using var temp = new TempFolder();
        var vault = new Vault(temp.PathTo("data"), new FakeKeyProtector());
        using var session = MemoryDatabase.Open();
        LookTests.Fill(session);
        using var screens = new Screens(session, vault, Language.English);
        var household = screens.Open<HouseholdView, HouseholdViewModel>(Screen.Household);
        var box = screens.Window.FindControl<HouseholdView>("HouseholdView")!.FindControl<TextBox>("NameBox")!;
        household.Name = "";
        Dispatcher.UIThread.RunJobs();

        var placeholder = box.GetVisualDescendants().OfType<TextBlock>().Single(block => block.IsEffectivelyVisible && block.Text == household.NamePlaceholder);
        var muted = (ISolidColorBrush)Application.Current!.FindResource("Muted")!;
        Assert.Equal(muted.Color, ((ISolidColorBrush)placeholder.Foreground!).Color);
        var opacity = placeholder.GetVisualAncestors().Append(placeholder).Aggregate(1.0, (product, visual) => product * visual.Opacity);
        Assert.True(opacity == 1, $"the placeholder is drawn at opacity {opacity}");

        screens.OnEach(screen => Assert.All(
            screens.Window.GetVisualDescendants().OfType<TextBlock>().Where(block => block.IsEffectivelyVisible && block.Classes.Contains("title")),
            title => Assert.True(AutomationProperties.GetHeadingLevel(title) > 0, $"{screen}: '{title.Text}' is no heading")));
    }

    [AvaloniaFact]
    public void NameAtImport_IsKeptWithTheAccount()
    {
        using var temp = new TempFolder();
        using var session = MemoryDatabase.Open();
        var path = temp.PathTo("rabobank.csv");
        File.Copy(TestFiles.PathOf("rabobank.csv"), path);
        var model = new ImportViewModel(() => session, () => Texts.For(Language.English));
        model.UseFiles([path]);
        var preview = Assert.Single(model.Accounts);
        preview.ChooseOwner(AccountOwner.Me);
        preview.Name = " Dagelijks ";

        model.Import();

        Assert.Equal("Dagelijks", Assert.Single(session.ListAccounts()).Name);
    }

    // Buttons, fields and pickers; not the parts inside a scroll bar or a picker.
    private static bool IsMeasured(Control control) =>
        control.IsEffectivelyVisible && control.TemplatedParent is null
        && (control.GetType() == typeof(Button) || control is TextBox or ComboBox);

    /// <summary>The real window at 1920 wide, walked screen by screen.</summary>
    private sealed class Screens : IDisposable
    {
        public Screens(VaultSession session, Vault vault, Language language)
        {
            Window = new MainWindow(session, vault, language, _ => { }) { Width = 1920, Height = 1080 };
            Window.Show();
            Dispatcher.UIThread.RunJobs();
        }

        public MainWindow Window { get; }

        public TModel Open<TView, TModel>(Screen screen)
            where TView : Control
        {
            var main = (MainViewModel)Window.DataContext!;
            main.Selected = main.Screens.Single(item => item.Screen == screen);
            Dispatcher.UIThread.RunJobs();
            return (TModel)Window.FindControl<TView>(typeof(TView).Name)!.DataContext!;
        }

        public void Click(string button) => Click(Window.FindControl<Button>(button)!);

        public void Click(string view, string button) => Click(Window.FindControl<Control>(view)!.FindControl<Button>(button)!);

        private static void Click(Button button)
        {
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();
        }

        public void OnEach(Action<Screen> check)
        {
            var main = (MainViewModel)Window.DataContext!;
            foreach (var screen in Enum.GetValues<Screen>())
            {
                main.Selected = main.Screens.Single(item => item.Screen == screen);
                Dispatcher.UIThread.RunJobs();
                check(screen);
            }
        }

        // What can be read on each screen: the drawn texts, and what a screen reader is told.
        public List<(Screen Screen, string Text)> TextsPerScreen()
        {
            var texts = new List<(Screen, string)>();
            OnEach(screen =>
            {
                foreach (var control in Window.GetVisualDescendants().OfType<Control>().Where(control => control.IsEffectivelyVisible))
                {
                    var drawn = (control as TextBlock)?.Text;
                    var spoken = ControlAutomationPeer.CreatePeerForElement(control).GetName();
                    texts.AddRange(new[] { drawn, spoken }.Where(text => !string.IsNullOrEmpty(text)).Select(text => (screen, text!)));
                }
            });
            return texts;
        }

        public void Dispose()
        {
            Window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }
}

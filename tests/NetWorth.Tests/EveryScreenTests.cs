using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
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

    // 1360 wide, and 960 by 540: a full screen of 1920 by 1080 at 200% zoom.
    [AvaloniaTheory]
    [InlineData(1920, 1080)]
    [InlineData(1360, 850)]
    [InlineData(960, 540)]
    public void TopBar_KeepsItsHeightAndStaysInTheWindow_WithFiltersOnlyWhereTheyWork(int width, int height)
    {
        using var temp = new TempFolder();
        var vault = new Vault(temp.PathTo("data"), new FakeKeyProtector());
        using var session = MemoryDatabase.Open();
        LookTests.Fill(session);
        using var screens = new Screens(session, vault, Language.Dutch);
        screens.Window.Width = width;
        screens.Window.Height = height;
        var heights = new Dictionary<Screen, double>();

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

        Assert.Single(heights.Values.Distinct());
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

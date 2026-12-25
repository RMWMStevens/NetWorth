using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Shapes;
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

/// <summary>
/// The (i) button and the text behind it (R3 to R5), on their own and on the real screens,
/// and the lay-out with every (i) open (R10).
/// </summary>
public sealed class MoreInfoTests
{
    private static MoreInfo Info(string about, string? more, MorePlacement placement = MorePlacement.Line) =>
        new()
        {
            Texts = Texts.For(Language.English),
            About = about,
            More = more,
            Placement = placement,
            Header = new TextBlock { Text = about, Classes = { "title" } },
        };

    private static Window Show(Control content, double width = 800, double height = 600)
    {
        var window = new Window { Width = width, Height = height, Content = content };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static T Part<T>(MoreInfo info, string name) where T : Control =>
        info.GetVisualDescendants().OfType<T>().First(control => control.Name == name);

    private static MoreInfoButton ButtonOf(MoreInfo info) => Part<MoreInfoButton>(info, "InfoButton");

    private static Border BoxOf(MoreInfo info) => Part<Border>(info, "MoreBox");

    // A real click on the button, not the control's own property.
    private static void Click(Window window, Control control) => Click(window, control, control.Bounds.Height / 2);

    // A real click at the given height inside the control.
    private static void Click(Window window, Control control, double y)
    {
        var point = control.TranslatePoint(new Point(control.Bounds.Width / 2, y), window)!.Value;
        window.MouseMove(point, RawInputModifiers.None);
        window.MouseDown(point, MouseButton.Left, RawInputModifiers.None);
        window.MouseUp(point, MouseButton.Left, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
    }

    private static Color ColorOf(string key) => ((ISolidColorBrush)Application.Current!.FindResource(key)!).Color;

    [AvaloniaFact]
    public void MoreInfo_ClosedAtFirst_AClickOpensOnlyItsOwnText()
    {
        var first = Info("First title", "First more text");
        var second = Info("Second title", "Second more text");
        var window = Show(new StackPanel { Children = { first, second } });
        try
        {
            Assert.False(BoxOf(first).IsVisible);
            Assert.False(BoxOf(second).IsVisible);

            Click(window, ButtonOf(first));
            Assert.True(BoxOf(first).IsVisible);
            Assert.False(BoxOf(second).IsVisible);

            Click(window, ButtonOf(first));
            Assert.False(BoxOf(first).IsVisible);
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    [AvaloniaFact]
    public void MoreInfo_TheOpenText_StandsInThePanelAtMost760WideWithParagraphs()
    {
        var info = Info("Title", "One paragraph\nTwo paragraph");
        var window = Show(new StackPanel { Children = { info } });
        try
        {
            Click(window, ButtonOf(info));

            var box = BoxOf(info);
            Assert.True(box.IsVisible);
            Assert.Same(window, TopLevel.GetTopLevel(box));
            Assert.Equal(760, box.MaxWidth);
            var paragraphs = Part<StackPanel>(info, "Paragraphs").Children.OfType<TextBlock>().ToList();
            Assert.Equal(2, paragraphs.Count);
            Assert.Equal("One paragraph", paragraphs[0].Text);
            Assert.Equal("Two paragraph", paragraphs[1].Text);
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    [AvaloniaFact]
    public void MoreInfo_WithoutMoreText_HasNoButton()
    {
        var info = Info("Title", "");
        var window = Show(new StackPanel { Children = { info } });
        try
        {
            Assert.False(Part<Border>(info, "ButtonSlot").IsVisible);
            Assert.False(BoxOf(info).IsVisible);
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    [AvaloniaFact]
    public void MoreInfoButton_Is44_NameAndExpandStateAndColours()
    {
        var info = Info("Save", "More text");
        var window = Show(new StackPanel { Children = { info } });
        try
        {
            var button = ButtonOf(info);
            Assert.Equal(44, button.Bounds.Width);
            Assert.Equal(44, button.Bounds.Height);
            var icon = info.GetVisualDescendants().OfType<Viewbox>().Single();
            Assert.Equal(20, icon.Bounds.Width);
            Assert.Equal(20, icon.Bounds.Height);

            var peer = ControlAutomationPeer.CreatePeerForElement(button);
            Assert.Equal("More about: Save", peer.GetName());
            var expand = Assert.IsAssignableFrom<IExpandCollapseProvider>(peer);
            Assert.Equal(ExpandCollapseState.Collapsed, expand.ExpandCollapseState);
            Assert.IsAssignableFrom<IInvokeProvider>(peer);

            // Closed: a 20 px icon in Muted, no ring.
            var ring = Part<Border>(info, "Ring");
            Assert.False(ring.IsVisible);
            var circle = Part<Ellipse>(info, "IconCircle");
            Assert.Equal(ColorOf("Muted"), ((ISolidColorBrush)circle.Stroke!).Color);

            Click(window, button);
            Assert.Equal(ExpandCollapseState.Expanded, expand.ExpandCollapseState);
            Assert.True(ring.IsVisible);
            Assert.Equal(32, ring.Bounds.Width);
            Assert.Equal(32, ring.Bounds.Height);
            Assert.Equal(ColorOf("Accent"), ((ISolidColorBrush)circle.Stroke!).Color);
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    [AvaloniaFact]
    public void MoreInfo_AfterATitle_TheRowStaysAsHighAsTheTitle()
    {
        var info = Info("Own IBANs", "More text", MorePlacement.Title);
        var window = Show(new Border { Padding = new Thickness(20), Child = new StackPanel { Children = { info } } });
        try
        {
            var header = Part<ContentPresenter>(info, "HeaderPresenter");
            var slot = Part<Border>(info, "ButtonSlot");
            var button = ButtonOf(info);
            Assert.Equal(44, button.Bounds.Height);
            Assert.True(slot.Bounds.Height < 44, $"the slot is {slot.Bounds.Height} high");
            Assert.Equal(header.Bounds.Height, slot.Bounds.Height, 1);
            // The button overflows the row, above and below, and is not cut off at the window's edge.
            var top = button.TranslatePoint(new Point(0, 0), slot)!.Value;
            Assert.True(top.Y < 0, $"the button starts at {top.Y} inside the slot");
            var inWindow = button.TranslatePoint(new Point(0, 0), window)!.Value;
            Assert.True(inWindow.Y >= 0, $"the button starts at {inWindow.Y} in the window");
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    [AvaloniaFact]
    public void MoreInfoButton_AfterATitle_TheWhole44PxReactsNotOnlyTheRow()
    {
        var info = Info("Own accounts", "More text", MorePlacement.Title);
        var window = Show(new Border { Padding = new Thickness(20), Child = new StackPanel { Children = { info } } });
        try
        {
            var button = ButtonOf(info);
            Assert.Equal(44, button.Bounds.Height);
            // The button overflows its row, above and below the control's own bounds; the whole
            // 44 px must react to the mouse, not only the part inside the row.
            Click(window, button, 2);
            Assert.True(info.IsOpen, "the top edge of the button did not react");
            Click(window, button, 42);
            Assert.False(info.IsOpen, "the bottom edge of the button did not react");
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    [AvaloniaFact]
    public void MoreInfo_OnALine_TheTextAndTheButtonAreLevel()
    {
        var info = Info("Save deletes the details", "More text", MorePlacement.Line);
        var window = Show(new StackPanel { Children = { info } });
        try
        {
            var header = Part<ContentPresenter>(info, "HeaderPresenter");
            var button = ButtonOf(info);
            // The presenter hugs the text and centers it in the row, so the text stands level with
            // the icon; stretched, the text would sit at the top of the 44 px row.
            Assert.True(header.Bounds.Height < button.Bounds.Height, $"the header presenter is {header.Bounds.Height} high in a {button.Bounds.Height} px row");
            var headerCenter = header.TranslatePoint(new Point(0, header.Bounds.Height / 2), window)!.Value.Y;
            var buttonCenter = button.TranslatePoint(new Point(0, button.Bounds.Height / 2), window)!.Value.Y;
            Assert.Equal(buttonCenter, headerCenter, 0);
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    [AvaloniaFact]
    public void MoreInfo_WithALongLine_TheTextWrapsAndStaysInside()
    {
        var info = new MoreInfo
        {
            Texts = Texts.For(Language.English),
            About = "file",
            More = "More text",
            Placement = MorePlacement.Line,
            Header = new TextBlock
            {
                Text = "transactions-export-from-the-bank-2026-01-01-until-2026-12-25.csv: Not a Rabobank CSV export, or a row in it is unreadable.",
                TextWrapping = TextWrapping.Wrap,
            },
        };
        var window = Show(new StackPanel { Children = { info } }, width: 400);
        try
        {
            var header = Part<ContentPresenter>(info, "HeaderPresenter");
            var text = header.GetVisualDescendants().OfType<TextBlock>().First();
            Assert.True(text.TextLayout!.TextLines.Count > 1, "the long line did not wrap");
            var inside = new Rect(0, 0, info.Bounds.Width, info.Bounds.Height).Inflate(1);
            Assert.True(inside.Contains(RectOf(text, info)), "the text runs outside the control");
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    [AvaloniaFact]
    public void MoreInfo_WithAHiddenShortLine_ThePresenterFollowsAndTakesNoRoom()
    {
        var line = new StackPanel { IsVisible = false };
        var info = new MoreInfo
        {
            Texts = Texts.For(Language.English),
            About = "Title",
            More = "More text",
            Placement = MorePlacement.Title,
            Header = new TextBlock { Text = "Title" },
            Short = line,
        };
        var window = Show(new StackPanel { Children = { info } });
        try
        {
            var presenter = Part<ContentPresenter>(info, "ShortPresenter");
            Assert.False(presenter.IsVisible);
            line.IsVisible = true;
            Dispatcher.UIThread.RunJobs();
            Assert.True(presenter.IsVisible);
            line.IsVisible = false;
            Dispatcher.UIThread.RunJobs();
            Assert.False(presenter.IsVisible);
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    [AvaloniaFact]
    public void MoreInfoButton_TabReachesItWithFocus_SpaceAndEnterWorkIt()
    {
        var before = new Button { Content = "Before" };
        var info = Info("Save", "More text");
        var window = Show(new StackPanel { Children = { before, info } });
        try
        {
            before.Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.RunJobs();
            var button = ButtonOf(info);

            window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);
            window.KeyReleaseQwerty(PhysicalKey.Tab, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            Assert.True(button.IsFocused);
            Assert.Equal(ColorOf("Accent"), ((ISolidColorBrush)button.BorderBrush!).Color);

            window.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None);
            window.KeyReleaseQwerty(PhysicalKey.Space, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            Assert.True(info.IsOpen);

            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            window.KeyReleaseQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            Assert.False(info.IsOpen);
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    [AvaloniaFact]
    public void MoreInfoButtons_OnOneScreen_HaveDifferentNames()
    {
        using var temp = new TempFolder();
        var vault = new Vault(temp.PathTo("data"), new FakeKeyProtector());
        using var session = MemoryDatabase.Open();
        LookTests.Fill(session);
        var window = new MainWindow(session, vault, Language.English, _ => { });
        try
        {
            window.Show();
            window.Width = 1920;
            window.Height = 1080;
            var main = (MainViewModel)window.DataContext!;
            foreach (var screen in Enum.GetValues<Screen>())
            {
                main.Selected = main.Screens.Single(item => item.Screen == screen);
                Dispatcher.UIThread.RunJobs();
                var view = window.FindControl<Control>($"{screen}View")!;
                var names = view.GetVisualDescendants().OfType<MoreInfoButton>()
                    .Where(button => button.IsEffectivelyVisible)
                    .Select(button => AutomationProperties.GetName(button))
                    .ToList();
                var duplicate = names.GroupBy(name => name).FirstOrDefault(group => group.Count() > 1);
                Assert.True(duplicate is null, $"{screen} has two (i) buttons named \"{duplicate?.Key}\"");
            }
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    [AvaloniaFact]
    public void MoreInfo_ALanguageSwitch_KeepsItOpenAndChangesTheText()
    {
        using var temp = new TempFolder();
        var vault = new Vault(temp.PathTo("data"), new FakeKeyProtector());
        using var session = MemoryDatabase.Open();
        LookTests.Fill(session);
        var window = new MainWindow(session, vault, Language.English, _ => { });
        try
        {
            window.Show();
            window.Width = 1920;
            window.Height = 1080;
            var main = (MainViewModel)window.DataContext!;
            main.Selected = main.Screens.Single(item => item.Screen == Screen.Values);
            Dispatcher.UIThread.RunJobs();

            var view = window.FindControl<Control>("ValuesView")!;
            var info = view.GetVisualDescendants().OfType<MoreInfo>().First();
            info.IsOpen = true;
            Dispatcher.UIThread.RunJobs();
            Assert.True(BoxOf(info).IsVisible);
            var english = Part<StackPanel>(info, "Paragraphs").Children.OfType<TextBlock>().First().Text;

            main.LanguageIndex = (int)Language.Dutch;
            Dispatcher.UIThread.RunJobs();

            Assert.True(info.IsOpen);
            Assert.True(BoxOf(info).IsVisible);
            var dutch = Texts.For(Language.Dutch);
            var paragraph = Part<StackPanel>(info, "Paragraphs").Children.OfType<TextBlock>().First().Text;
            Assert.Equal(dutch.ValuesNoteMore.Split('\n')[0], paragraph);
            Assert.NotEqual(english, paragraph);
            var button = ButtonOf(info);
            Assert.Equal(string.Format(dutch.MoreAbout, dutch.ValuesByHand), AutomationProperties.GetName(button));
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    [AvaloniaFact]
    public void MoreInfo_ALanguageSwitchOnImport_KeepsTheRefusedFileInfoOpen()
    {
        using var temp = new TempFolder();
        var vault = new Vault(temp.PathTo("data"), new FakeKeyProtector());
        using var session = MemoryDatabase.Open();
        LookTests.Fill(session);
        var window = new MainWindow(session, vault, Language.English, _ => { });
        try
        {
            window.Show();
            window.Width = 1920;
            window.Height = 1080;
            var main = (MainViewModel)window.DataContext!;
            main.Selected = main.Screens.Single(item => item.Screen == Screen.Import);
            Dispatcher.UIThread.RunJobs();

            var import = (ImportViewModel)window.FindControl<ImportView>("ImportView")!.DataContext!;
            var good = temp.PathTo("rabobank.csv");
            File.Copy(TestFiles.PathOf("rabobank.csv"), good);
            var refused = temp.PathTo("unknown.csv");
            File.WriteAllText(refused, "First,Second\nVoorbeeldregel,1\n");
            import.UseFiles([good, refused]);
            Dispatcher.UIThread.RunJobs();

            var view = window.FindControl<Control>("ImportView")!;
            MoreInfo RefusedInfo() => view.GetVisualDescendants().OfType<MoreInfo>().First(info => info.About == "unknown.csv");
            var info = RefusedInfo();
            info.IsOpen = true;
            Dispatcher.UIThread.RunJobs();
            Assert.True(BoxOf(info).IsVisible);
            var english = Part<StackPanel>(info, "Paragraphs").Children.OfType<TextBlock>().First().Text;

            // An owner pick re-reads the ready rows; the open (i) stays open.
            foreach (var account in import.Accounts)
            {
                account.ChooseOwner(AccountOwner.Me);
            }

            Dispatcher.UIThread.RunJobs();
            Assert.True(RefusedInfo().IsOpen, "an owner pick closed the (i) of the refused file");

            main.LanguageIndex = (int)Language.Dutch;
            Dispatcher.UIThread.RunJobs();

            var after = RefusedInfo();
            Assert.True(after.IsOpen, "a language switch closed the (i) of the refused file");
            Assert.True(BoxOf(after).IsVisible);
            var dutch = Part<StackPanel>(after, "Paragraphs").Children.OfType<TextBlock>().First().Text;
            Assert.NotEqual(english, dutch);
            Assert.Equal(Assert.Single(import.RefusedLines).More!.Split('\n')[0], dutch);
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    [AvaloniaFact]
    public void MoreInfo_ALanguageSwitchOnHousehold_KeepsTheStricterLevelInfoOpen()
    {
        using var temp = new TempFolder();
        var vault = new Vault(temp.PathTo("data"), new FakeKeyProtector());
        using var session = MemoryDatabase.Open();
        LookTests.Fill(session);
        var window = new MainWindow(session, vault, Language.English, _ => { });
        try
        {
            window.Show();
            window.Width = 1920;
            window.Height = 1080;
            var main = (MainViewModel)window.DataContext!;
            main.Selected = main.Screens.Single(item => item.Screen == Screen.Household);
            Dispatcher.UIThread.RunJobs();

            var household = (HouseholdViewModel)window.FindControl<HouseholdView>("HouseholdView")!.DataContext!;
            var english = Texts.For(Language.English);
            household.LevelIndex = (int)AccountLevel.BalancesOnly;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(english.LevelStricterNote, household.Note);

            var view = window.FindControl<Control>("HouseholdView")!;
            var info = view.GetVisualDescendants().OfType<MoreInfo>().First(item => item.More == english.LevelStricterNoteMore);
            info.IsOpen = true;
            Dispatcher.UIThread.RunJobs();
            Assert.True(BoxOf(info).IsVisible);

            main.LanguageIndex = (int)Language.Dutch;
            Dispatcher.UIThread.RunJobs();

            var dutch = Texts.For(Language.Dutch);
            Assert.True(info.IsOpen, "a language switch closed the (i) of the stricter-level warning");
            Assert.True(BoxOf(info).IsVisible);
            Assert.Equal(dutch.LevelStricterNote, household.Note);
            var paragraph = Part<StackPanel>(info, "Paragraphs").Children.OfType<TextBlock>().First().Text;
            Assert.Equal(dutch.LevelStricterNoteMore.Split('\n')[0], paragraph);
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    [AvaloniaFact]
    public void Household_WithEveryInfoClosed_Fits1920x1080WithoutScrolling()
    {
        using var temp = new TempFolder();
        var vault = new Vault(temp.PathTo("data"), new FakeKeyProtector());
        using var session = MemoryDatabase.Open();
        LookTests.Fill(session);
        var window = new MainWindow(session, vault, Language.English, _ => { });
        try
        {
            window.Show();
            window.Width = 1920;
            window.Height = 1080;
            var main = (MainViewModel)window.DataContext!;
            main.Selected = main.Screens.Single(item => item.Screen == Screen.Household);
            Dispatcher.UIThread.RunJobs();

            var view = window.FindControl<Control>("HouseholdView")!;
            Assert.All(view.GetVisualDescendants().OfType<MoreInfo>(), info => Assert.False(info.IsOpen));
            var scroll = view.GetVisualDescendants().OfType<ScrollViewer>().First(viewer => viewer.Name == "PageScroller");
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

    [AvaloniaTheory]
    [InlineData(1920, 1080, Language.English)]
    [InlineData(1920, 1080, Language.Dutch)]
    [InlineData(1360, 850, Language.English)]
    [InlineData(1360, 850, Language.Dutch)]
    [InlineData(960, 540, Language.English)]
    [InlineData(960, 540, Language.Dutch)]
    public void Screens_WithEveryInfoOpen_CutNoNewTextAndCoverNoControl(double width, double height, Language language)
    {
        using var temp = new TempFolder();
        var vault = new Vault(temp.PathTo("data"), new FakeKeyProtector());
        using var session = MemoryDatabase.Open();
        LookTests.Fill(session);
        var window = new MainWindow(session, vault, language, _ => { });
        try
        {
            window.Show();
            window.Width = width;
            window.Height = height;
            var main = (MainViewModel)window.DataContext!;

            // Import shows its (i)s only after a pick: one good file and two the app cannot read,
            // both with a long name. One misses columns, so its (i) names them; one has a row of
            // another shape, so its reason is a long line that must wrap at a narrow width.
            var import = (ImportViewModel)window.FindControl<ImportView>("ImportView")!.DataContext!;
            var good = temp.PathTo("rabobank.csv");
            File.Copy(TestFiles.PathOf("rabobank.csv"), good);
            var missing = temp.PathTo("transactions-export-from-the-bank-2026-01-01-until-2026-12-25.csv");
            File.WriteAllText(missing, "First,Second\nVoorbeeldregel,1\n");
            var unreadable = temp.PathTo("export-from-the-bank-2026-01-01-until-2026-12-25.csv");
            var lines = File.ReadAllLines(TestFiles.PathOf("rabobank.csv"));
            File.WriteAllLines(unreadable, [lines[0], lines[1] + ",extra"]);
            import.UseFiles([good, missing, unreadable]);
            Dispatcher.UIThread.RunJobs();

            foreach (var screen in Enum.GetValues<Screen>())
            {
                main.Selected = main.Screens.Single(item => item.Screen == screen);
                Dispatcher.UIThread.RunJobs();
                AssertScreen(window, screen, language);
            }

            // After the import the same screen holds the report and "To look at", each with their (i).
            main.Selected = main.Screens.Single(item => item.Screen == Screen.Import);
            Dispatcher.UIThread.RunJobs();
            foreach (var account in import.Accounts)
            {
                account.ChooseOwner(AccountOwner.Me);
            }

            Assert.True(import.CanImport, "the pick should be importable, or the after-import check never runs");
            import.Import();
            Dispatcher.UIThread.RunJobs();
            AssertScreen(window, Screen.Import, language);
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    private static void AssertScreen(Window window, Screen screen, Language language)
    {
        var view = window.FindControl<Control>($"{screen}View")!;
        AssertTextsInsideInfoFit(view, screen, language);
        var closed = CutTexts(view);
        foreach (var info in view.GetVisualDescendants().OfType<MoreInfo>())
        {
            info.IsOpen = true;
        }

        Dispatcher.UIThread.RunJobs();
        Dispatcher.UIThread.RunJobs();

        // Opening an (i) may not cut text that stood whole before, at any width. Tables trim long
        // cell texts at narrow widths with or without the (i)s; that standing behaviour is not this test's.
        var opened = CutTexts(view);
        Assert.True(closed.SetEquals(opened), $"{screen}: with every (i) open the cut texts change: only closed [{string.Join("; ", closed.Except(opened))}], only open [{string.Join("; ", opened.Except(closed))}]");
        AssertTextsInsideInfoFit(view, screen, language);

        foreach (var button in view.GetVisualDescendants().OfType<MoreInfoButton>().Where(button => button.IsEffectivelyVisible))
        {
            var area = RectOf(button, view);
            var icon = RectOf(button.GetVisualDescendants().OfType<Viewbox>().Single(), view);
            var name = AutomationProperties.GetName(button);
            foreach (var other in view.GetVisualDescendants().OfType<Control>())
            {
                if (other == button || !other.IsEffectivelyVisible || other.GetVisualAncestors().Contains(button))
                {
                    continue;
                }

                if (other is Button or ComboBox or TextBox or ListBox or CheckBox)
                {
                    AssertCovered(screen, name, area, RectOf(other, view), $"{other.GetType().Name} \"{other.Name}\"");
                }
                else if (other is TextBlock block && !string.IsNullOrEmpty(block.Text))
                {
                    // Only the drawn icon may not cover text; the 44 px click area may hang over a line.
                    AssertCovered(screen, name, icon, RectOf(block, view), $"the text \"{block.Text}\"");
                }
            }
        }
    }

    // Every visible text inside a MoreInfo ends within the control's bounds, closed and open. A
    // line cut by its parent passes the cut-texts check above (it looks the same open and closed),
    // so this reads the bounds directly.
    private static void AssertTextsInsideInfoFit(Control view, Screen screen, Language language)
    {
        foreach (var info in view.GetVisualDescendants().OfType<MoreInfo>().Where(info => info.IsEffectivelyVisible))
        {
            var right = info.Bounds.Width + 1;
            var bottom = info.Bounds.Height + 1;
            foreach (var block in info.GetVisualDescendants().OfType<TextBlock>())
            {
                if (!block.IsEffectivelyVisible || string.IsNullOrEmpty(block.Text))
                {
                    continue;
                }

                var rect = RectOf(block, info);
                Assert.True(
                    rect.X >= -1 && rect.Y >= -1 && rect.Right <= right && rect.Bottom <= bottom,
                    $"{language} {screen}: the text \"{block.Text}\" runs outside its (i) control (at {rect.X:0.#},{rect.Y:0.#} to {rect.Right:0.#},{rect.Bottom:0.#}, the control is {info.Bounds.Width:0.#} x {info.Bounds.Height:0.#})");
            }
        }
    }

    private static HashSet<string> CutTexts(Control view) =>
        view.GetVisualDescendants().OfType<TextBlock>()
            .Where(block => block.IsEffectivelyVisible && !string.IsNullOrEmpty(block.Text) && block.TextLayout is not null
                && block.TextLayout.TextLines.Any(line => line.HasCollapsed))
            .Select(block => block.Text!)
            .ToHashSet();

    private static void AssertCovered(Screen screen, string? name, Rect first, Rect second, string what)
    {
        var overlap = first.Intersect(second);
        Assert.True(overlap.Width <= 0.5 || overlap.Height <= 0.5, $"{screen}: the (i) \"{name}\" covers {what} by {overlap.Width:0.#} x {overlap.Height:0.#} px");
    }

    private static Rect RectOf(Visual visual, Visual relativeTo)
    {
        var topLeft = visual.TranslatePoint(new Point(0, 0), relativeTo)!.Value;
        return new Rect(topLeft, visual.Bounds.Size);
    }
}

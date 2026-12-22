using System.Globalization;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using NetWorth.App;
using NetWorth.Lib;

namespace NetWorth.Tests;

public class MainWindowTests
{
    [AvaloniaFact]
    public void LanguageSwitch_ToDutch_ChangesEveryTextWithoutRestartAndSavesIt()
    {
        var saved = new List<Language>();
        var window = Show(Language.English, saved.Add);
        Assert.Contains("Overview", TextsOf(window));

        window.FindControl<ComboBox>("LanguageBox")!.SelectedIndex = (int)Language.Dutch;
        Dispatcher.UIThread.RunJobs();

        var texts = TextsOf(window);
        foreach (var expected in new[] { "Overzicht", "Uitgaven", "Vaste lasten", "Transacties", "Importeren", "Gezamenlijk", "Waarden, 1 januari", "Huishouden", "Taal", "Dit scherm komt in een latere versie." })
        {
            Assert.Contains(expected, texts);
        }

        Assert.DoesNotContain("Overview", texts);
        Assert.Equal([Language.Dutch], saved);
        Assert.Equal("nl-NL", CultureInfo.CurrentCulture.Name);
    }

    [AvaloniaFact]
    public void Navigation_OpenScreen_ShowsABarAndNotOnlyAColour()
    {
        var window = Show(Language.English);
        var navigation = window.FindControl<ListBox>("Navigation")!;

        var (open, other) = (BarOf(navigation, 0), BarOf(navigation, 1));

        Assert.Equal(3, open.BorderThickness.Left);
        Assert.Equal(Color.Parse("#74c9dc"), ((ISolidColorBrush)open.BorderBrush!).Color);
        Assert.Equal(Colors.Transparent, ((ISolidColorBrush)other.BorderBrush!).Color);
    }

    [AvaloniaFact]
    public void Navigation_ArrowKey_OpensTheNextScreen()
    {
        var window = Show(Language.English);
        var navigation = window.FindControl<ListBox>("Navigation")!;
        navigation.ContainerFromIndex(0)!.Focus(NavigationMethod.Tab);

        window.KeyPressQwerty(PhysicalKey.ArrowDown, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal("Spending", window.FindControl<TextBlock>("Heading")!.Text);
    }

    [AvaloniaFact]
    public void Controls_AtTheSmallestWindow_AreAtLeast44PixelsHigh()
    {
        var window = Show(Language.Dutch);
        window.Width = window.MinWidth;
        window.Height = window.MinHeight;
        Dispatcher.UIThread.RunJobs();

        var items = window.GetVisualDescendants().OfType<ListBoxItem>().ToList();

        Assert.NotEmpty(items);
        Assert.All(items, item => Assert.True(item.Bounds.Height >= 44, $"{item} is {item.Bounds.Height} high"));
        Assert.True(window.FindControl<ComboBox>("LanguageBox")!.Bounds.Height >= 44);
    }

    private static MainWindow Show(Language language, Action<Language>? save = null)
    {
        var window = new MainWindow { DataContext = new MainViewModel(language, save ?? (_ => { })) };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    // What is drawn, not what the list item asks for: the theme decides which of the two shows.
    private static ContentPresenter BarOf(ListBox list, int index) =>
        list.ContainerFromIndex(index)!.GetVisualDescendants().OfType<ContentPresenter>().First(presenter => presenter.Name == "PART_ContentPresenter");

    private static List<string> TextsOf(Window window) =>
        [.. window.GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text ?? "")
            .Concat(window.GetVisualDescendants().OfType<Label>().Select(label => label.Content as string ?? ""))];
}

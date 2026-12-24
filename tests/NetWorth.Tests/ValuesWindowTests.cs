using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using NetWorth.App;
using NetWorth.DAL;
using NetWorth.Lib;

namespace NetWorth.Tests;

/// <summary>The Values screen in the real window: typing a value, the two panels and a language switch.</summary>
public class ValuesWindowTests
{
    [AvaloniaTheory]
    [InlineData(1920, 1080)]
    [InlineData(680, 800)]
    public void Values_SavesATypedValueAndShowsIt_AtEveryWidth(int width, int height)
    {
        using var temp = new TempFolder();
        var vault = new Vault(temp.PathTo("data"), new FakeKeyProtector());
        vault.Create(RecoveryKey.Generate());
        var session = vault.OpenWithWindowsKey();
        session.AddAccount(1);
        var window = new MainWindow(session, vault, Language.English, _ => { });
        try
        {
            window.Show();
            window.Width = width;
            window.Height = height;
            var main = (MainViewModel)window.DataContext!;
            main.Selected = main.Screens.Single(item => item.Screen == Screen.Values);
            Render();

            var view = Find<ValuesView>(window, "ValuesView");
            Assert.True(view.IsVisible);
            Assert.True(Find<FiltersView>(window, "FiltersView").IsVisible);
            Find<TextBox>(view, "ValueBox").Text = "412.000";
            Find<Button>(view, "SaveValueButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Render();

            var list = Find<ListBox>(view, "ValueList");
            Assert.Equal(1, list.ItemCount);
            var row = (ListBoxItem)list.ContainerFromIndex(0)!;
            Assert.True(row.Bounds.Height >= 44, $"a row is {row.Bounds.Height} high");
            Assert.Contains("€ 412.000,00", row.GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text));

            var values = Find<Border>(view, "ValuesPanel");
            var january = Find<Border>(view, "JanuaryPanel");
            var valuesEnd = values.TranslatePoint(new Point(values.Bounds.Width, values.Bounds.Height), view)!.Value;
            var januaryStart = january.TranslatePoint(new Point(0, 0), view)!.Value;
            if (width < 1040)
                Assert.True(januaryStart.Y >= valuesEnd.Y, "1 January does not sit under the values");
            else
                Assert.True(januaryStart.X >= valuesEnd.X, "1 January does not sit next to the values");

            // Picking a row enables Remove.
            var remove = Find<Button>(view, "RemoveButton");
            Assert.False(remove.IsEnabled);
            list.SelectedIndex = 0;
            Render();
            Assert.True(remove.IsEnabled);

            // A language switch keeps the form's picks.
            var kinds = Find<ComboBox>(view, "KindBox");
            kinds.SelectedIndex = (int)HandValueKind.Pension;
            main.LanguageIndex = (int)Language.Dutch;
            Render();
            Assert.Equal((int)HandValueKind.Pension, kinds.SelectedIndex);
            Assert.Equal("Pensioen per jaar", kinds.SelectedItem);
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
            session.Dispose();
        }
    }

    [AvaloniaFact]
    public void YearBox_AnotherYearPicked_ShowsTheBalancesOfThatYear()
    {
        using var temp = new TempFolder();
        var vault = new Vault(temp.PathTo("data"), new FakeKeyProtector());
        vault.Create(RecoveryKey.Generate());
        var session = vault.OpenWithWindowsKey();
        session.SetHandValue(new HandValue(HandValueKind.Investments, AccountOwner.Me, new DateOnly(2020, 5, 1), 100_000));
        var window = new MainWindow(session, vault, Language.English, _ => { });
        try
        {
            window.Show();
            var main = (MainViewModel)window.DataContext!;
            main.Selected = main.Screens.Single(item => item.Screen == Screen.Values);
            Render();
            var view = Find<ValuesView>(window, "ValuesView");
            var model = (ValuesViewModel)view.DataContext!;
            var years = Find<ComboBox>(view, "YearBox");

            years.SelectedIndex = 1;
            Render();

            Assert.Equal(1, years.SelectedIndex);
            Assert.EndsWith((DateTime.Today.Year - 1).ToString(CultureInfo.InvariantCulture), model.JanuaryTitle, StringComparison.Ordinal);
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
            session.Dispose();
        }
    }

    private static void Render()
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    private static T Find<T>(Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().First(control => control.Name == name);
}

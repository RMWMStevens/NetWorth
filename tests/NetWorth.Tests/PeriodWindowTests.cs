using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using NetWorth.App;
using NetWorth.DAL;
using NetWorth.Lib;

namespace NetWorth.Tests;

/// <summary>The period box in the real window: a new list of choices never loses or saves a pick.</summary>
public sealed class PeriodWindowTests
{
    [AvaloniaFact]
    public void PeriodBox_AfterNewLists_KeepsThePickAndShowsTheNameAlone()
    {
        using var temp = new TempFolder();
        var vault = new Vault(temp.PathTo("data"), new FakeKeyProtector());
        using var session = MemoryDatabase.Open();
        session.Pay(session.AddAccount(1), new DateOnly(2018, 12, 25), 1_000);
        var window = new MainWindow(session, vault, Language.English, _ => { });
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var box = window.GetVisualDescendants().OfType<ComboBox>().Single(combo => combo.Name == "PeriodBox");
        Assert.Equal(0, box.SelectedIndex);

        box.SelectedIndex = 4;
        Dispatcher.UIThread.RunJobs();
        window.FindControl<ComboBox>("LanguageBox")!.SelectedIndex = (int)Language.Dutch;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(4, box.SelectedIndex);
        Assert.Equal("12", session.FindMetaValue(SettingKeys.Period)?.Value);
        var shown = box.GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text).OfType<string>().ToList();
        Assert.Equal([string.Format(Texts.For(Language.Dutch).LastMonths, 12)], shown);
        window.Close();
        Dispatcher.UIThread.RunJobs();
    }
}

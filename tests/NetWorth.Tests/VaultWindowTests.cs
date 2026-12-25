using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using NetWorth.App;
using NetWorth.DAL;
using NetWorth.Lib;

namespace NetWorth.Tests;

/// <summary>The setup windows draw, their bindings work, and their buttons keep the size and contrast rules.</summary>
public sealed class VaultWindowTests
{
    [AvaloniaFact]
    public void FirstRun_ThenCreate_ShowsTheChoiceThenTheKey()
    {
        using var temp = new TempFolder();
        var vault = FileVault.At(temp.PathTo("data"), new FakeKeyProtector());
        var texts = Texts.For(Language.English);
        var window = new VaultWindow(vault, texts, VaultMode.FirstRun);
        window.Show();
        Dispatcher.UIThread.RunJobs();

        Assert.Contains(texts.FirstRunExplanation, TextsOf(window));

        var model = (VaultViewModel)window.DataContext!;
        model.Create();
        Dispatcher.UIThread.RunJobs();

        Assert.Contains(model.RecoveryKeyText!, TextsOf(window));
        Assert.Contains(texts.RecoveryKeyWarning, TextsOf(window));
        AssertButtonsKeepTheRules(window);
    }

    [AvaloniaFact]
    public void Unlock_WithAWrongKey_ShowsTheError()
    {
        using var temp = new TempFolder();
        var vault = FileVault.At(temp.PathTo("data"), new FakeKeyProtector());
        vault.Create(RecoveryKey.Generate());
        var texts = Texts.For(Language.Dutch);
        var window = new VaultWindow(vault, texts, VaultMode.Unlock);
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var model = (VaultViewModel)window.DataContext!;
        model.KeyInput = RecoveryKey.Generate().ToString();
        model.Unlock();
        Dispatcher.UIThread.RunJobs();

        Assert.Contains(texts.WrongKey, TextsOf(window));
        AssertButtonsKeepTheRules(window);
    }

    [AvaloniaFact]
    public void MessageWindow_ShowsTheTextAndAnOkButton()
    {
        var window = new MessageWindow(Texts.For(Language.Dutch), "De back-up is teruggezet.");
        window.Show();
        Dispatcher.UIThread.RunJobs();

        Assert.Contains("De back-up is teruggezet.", TextsOf(window));
        AssertButtonsKeepTheRules(window);
    }

    [AvaloniaFact]
    public void Unlock_KeyFieldHasALabelAndTheErrorIsAnnounced()
    {
        using var temp = new TempFolder();
        var vault = FileVault.At(temp.PathTo("data"), new FakeKeyProtector());
        vault.Create(RecoveryKey.Generate());
        var texts = Texts.For(Language.English);
        var window = new VaultWindow(vault, texts, VaultMode.Unlock);
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var box = window.FindControl<TextBox>("UnlockKeyBox")!;
        Assert.Equal(texts.RecoveryKeyLabel, AutomationProperties.GetName(box));
        var label = window.GetVisualDescendants().OfType<Label>().First();
        Assert.Same(box, label.Target);
        Assert.Equal(texts.RecoveryKeyLabel, label.Content);

        var model = (VaultViewModel)window.DataContext!;
        model.KeyInput = RecoveryKey.Generate().ToString();
        model.Unlock();
        Dispatcher.UIThread.RunJobs();

        var error = window.GetVisualDescendants().OfType<TextBlock>()
            .Single(block => AutomationProperties.GetLiveSetting(block) == AutomationLiveSetting.Polite);
        Assert.Equal(texts.WrongKey, error.Text);
    }

    [AvaloniaFact]
    public void KeyShown_ReadOnlyKeyFieldHasAnAccessibleName()
    {
        using var temp = new TempFolder();
        var vault = FileVault.At(temp.PathTo("data"), new FakeKeyProtector());
        var texts = Texts.For(Language.English);
        var window = new VaultWindow(vault, texts, VaultMode.FirstRun);
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var model = (VaultViewModel)window.DataContext!;
        model.Create();
        Dispatcher.UIThread.RunJobs();

        var box = window.GetVisualDescendants().OfType<TextBox>().Single(b => b.IsReadOnly);
        Assert.Equal(texts.RecoveryKeyTitle, AutomationProperties.GetName(box));
    }

    private static void AssertButtonsKeepTheRules(Window window)
    {
        // A CheckBox is a Button in Avalonia, but its text sits on the window background, not on a button face.
        var buttons = window.GetVisualDescendants().OfType<Button>()
            .Where(button => button.IsEffectivelyVisible && button.GetType() == typeof(Button))
            .ToList();
        // One filled button per window: the main action.
        Assert.Single(buttons, button => button.Classes.Contains("main"));
        foreach (var button in buttons)
        {
            Assert.True(button.Bounds.Height >= 44, $"'{button.Content}' is {button.Bounds.Height} high");
            // What is drawn: the button paints its own background, and the text inherits its foreground.
            var ratio = ColorTests.Ratio(((ISolidColorBrush)button.Foreground!).Color, ((ISolidColorBrush)button.Background!).Color);
            Assert.True(ratio >= 4.5, $"'{button.Content}' on its background is {ratio:0.00}:1");
        }

        foreach (var box in window.GetVisualDescendants().OfType<CheckBox>().Where(box => box.IsEffectivelyVisible))
        {
            Assert.True(box.Bounds.Height >= 44, $"'{box.Content}' is {box.Bounds.Height} high");
            var ratio = ColorTests.Ratio(((ISolidColorBrush)box.Foreground!).Color, ((ISolidColorBrush)window.Background!).Color);
            Assert.True(ratio >= 4.5, $"'{box.Content}' on the window is {ratio:0.00}:1");
        }
    }

    private static List<string> TextsOf(Window window) =>
        [.. window.GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text ?? ""),
            .. window.GetVisualDescendants().OfType<AccessText>().Select(text => text.Text ?? ""),
            .. window.GetVisualDescendants().OfType<TextBox>().Select(box => box.Text ?? "")];
}

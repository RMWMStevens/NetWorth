using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace NetWorth.App;

/// <summary>Where the (i) stands: after a panel title, on a line of its own, or at the right of a field.</summary>
public enum MorePlacement
{
    Title,
    Line,
    Field,
}

/// <summary>
/// The (i) button with the text it opens: the short line stays in sight, the rest opens in the panel
/// after a click on the (i). Closed at first; a click opens or closes only this text, never in a
/// pop-up. The button is hidden when there is no More text. A \n in the More text starts a new
/// paragraph.
/// </summary>
public partial class MoreInfo : UserControl
{
    public static readonly StyledProperty<string?> AboutProperty = AvaloniaProperty.Register<MoreInfo, string?>(nameof(About));
    public static readonly StyledProperty<string?> MoreProperty = AvaloniaProperty.Register<MoreInfo, string?>(nameof(More));
    public static readonly StyledProperty<Texts?> TextsProperty = AvaloniaProperty.Register<MoreInfo, Texts?>(nameof(Texts));
    public static readonly StyledProperty<object?> HeaderProperty = AvaloniaProperty.Register<MoreInfo, object?>(nameof(Header));
    public static readonly StyledProperty<object?> ShortProperty = AvaloniaProperty.Register<MoreInfo, object?>(nameof(Short));
    public static readonly StyledProperty<object?> TrailingProperty = AvaloniaProperty.Register<MoreInfo, object?>(nameof(Trailing));
    public static readonly StyledProperty<MorePlacement> PlacementProperty = AvaloniaProperty.Register<MoreInfo, MorePlacement>(nameof(Placement));

    private readonly bool _ready;

    public MoreInfo()
    {
        InitializeComponent();
        InfoButton.BorderBrush = Brushes.Transparent;
        InfoButton.IsCheckedChanged += (_, _) => ApplyState();
        // The focus ring follows the keyboard, not a mouse click.
        InfoButton.GotFocus += (_, args) => UpdateFocusRing(args.NavigationMethod is NavigationMethod.Tab or NavigationMethod.Directional);
        InfoButton.LostFocus += (_, _) => UpdateFocusRing(false);
        // A short line that is hidden takes no room and no gap.
        RootPanel.LayoutUpdated += (_, _) => UpdateShortAndTrailing();
        ApplyPlacement();
        UpdateButton();
        ApplyState();
        _ready = true;
    }

    /// <summary>What the (i) is about; its name is "More about: {About}".</summary>
    public string? About { get => GetValue(AboutProperty); set => SetValue(AboutProperty, value); }

    /// <summary>The text behind the (i); empty means no button.</summary>
    public string? More { get => GetValue(MoreProperty); set => SetValue(MoreProperty, value); }

    /// <summary>The texts of the current language, for the name of the button.</summary>
    public Texts? Texts { get => GetValue(TextsProperty); set => SetValue(TextsProperty, value); }

    /// <summary>What stands left of the button: the title, the line or the field it explains.</summary>
    public object? Header { get => GetValue(HeaderProperty); set => SetValue(HeaderProperty, value); }

    /// <summary>The short line under the header, where the open text starts below.</summary>
    public object? Short { get => GetValue(ShortProperty); set => SetValue(ShortProperty, value); }

    /// <summary>What stands at the right of the header row, past the button.</summary>
    public object? Trailing { get => GetValue(TrailingProperty); set => SetValue(TrailingProperty, value); }

    public MorePlacement Placement { get => GetValue(PlacementProperty); set => SetValue(PlacementProperty, value); }

    /// <summary>Whether the text is open. Kept over a language switch; a test or the picture run sets it.</summary>
    public bool IsOpen { get => InfoButton.IsChecked == true; set => InfoButton.IsChecked = value; }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        // During InitializeComponent the named parts do not exist yet; the constructor sets the state after.
        if (!_ready)
        {
            return;
        }

        if (change.Property == HeaderProperty)
        {
            HeaderPresenter.Content = Header;
        }
        else if (change.Property == ShortProperty)
        {
            ShortPresenter.Content = Short;
        }
        else if (change.Property == TrailingProperty)
        {
            TrailingPresenter.Content = Trailing;
        }
        else if (change.Property == MoreProperty)
        {
            FillParagraphs();
        }
        else if (change.Property == AboutProperty || change.Property == TextsProperty)
        {
            UpdateName();
        }
        else if (change.Property == PlacementProperty)
        {
            ApplyPlacement();
        }

        UpdateButton();
        UpdateShortAndTrailing();
    }

    private void ApplyPlacement()
    {
        if (Placement == MorePlacement.Field)
        {
            // The field takes the width; the button stands at its right.
            HeaderRow.ColumnDefinitions = new ColumnDefinitions("*,Auto");
            Grid.SetColumn(ButtonSlot, 1);
            ButtonSlot.Height = double.NaN;
        }
        else
        {
            // The button hugs the title or the line; what trails stands at the right of the row.
            HeaderRow.ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*");
            Grid.SetColumn(ButtonSlot, 1);
            Grid.SetColumn(TrailingPresenter, 2);
            ButtonSlot.Height = double.NaN;
            FitButtonToHeader();
        }
    }

    // After a title the button overflows its row, so the panel stays as high as it was. The presenter
    // stretches to the row, so its desired height is what the title needs; setting the slot to it asks
    // for one more pass, which ArrangeOverride gives.
    protected override Size ArrangeOverride(Size finalSize)
    {
        var arranged = base.ArrangeOverride(finalSize);
        FitButtonToHeader();
        return arranged;
    }

    private void FitButtonToHeader()
    {
        if (Placement == MorePlacement.Title && HeaderPresenter.DesiredSize.Height > 0)
        {
            ButtonSlot.Height = HeaderPresenter.DesiredSize.Height;
        }
    }

    private void UpdateButton()
    {
        var has = !string.IsNullOrEmpty(More);
        ButtonSlot.IsVisible = has;
        if (!has)
        {
            InfoButton.IsChecked = false;
        }

        ShowText();
    }

    private void UpdateShortAndTrailing()
    {
        ShortPresenter.IsVisible = Short is null ? false : Short is Control shortContent ? shortContent.IsVisible : true;
        TrailingPresenter.IsVisible = Trailing is not null
            && Placement != MorePlacement.Field
            && (Trailing is not Control trailing || trailing.IsVisible);
    }

    // The icon turns from Muted to Accent on a ring of Soft when the text is open.
    private void ApplyState()
    {
        var open = IsOpen;
        Ring.IsVisible = open;
        var brush = Resource(open ? "Accent" : "Muted");
        IconCircle.Stroke = brush;
        Stem.Fill = brush;
        Dot.Fill = brush;
        ShowText();
    }

    private void UpdateFocusRing(bool keyboard) => InfoButton.BorderBrush = keyboard ? Resource("Accent") : Brushes.Transparent;

    private void ShowText() => MoreBox.IsVisible = IsOpen && Paragraphs.Children.Count > 0;

    private void FillParagraphs()
    {
        Paragraphs.Children.Clear();
        foreach (var line in (More ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            Paragraphs.Children.Add(new TextBlock { Text = line, TextWrapping = TextWrapping.Wrap });
        }

        ShowText();
    }

    private void UpdateName()
    {
        var format = Texts?.MoreAbout;
        AutomationProperties.SetName(InfoButton, format is null ? About : string.Format(CultureInfo.CurrentCulture, format, About ?? ""));
    }

    private static IBrush Resource(string key) => (IBrush)Application.Current!.FindResource(key)!;
}

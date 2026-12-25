using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Media;

namespace NetWorth.App;

/// <summary>
/// Who paid in, as one bar in two parts with a name and percentage in each. The table under it has
/// the amounts; a screen reader gets the names and percentages from the control's own name.
/// </summary>
public sealed class SplitBar : Control
{
    private const double BarHeight = 36;

    public static readonly StyledProperty<double> MinePartProperty = AvaloniaProperty.Register<SplitBar, double>(nameof(MinePart));

    public static readonly StyledProperty<string> MineLabelProperty = AvaloniaProperty.Register<SplitBar, string>(nameof(MineLabel), "");

    public static readonly StyledProperty<string> PartnerLabelProperty = AvaloniaProperty.Register<SplitBar, string>(nameof(PartnerLabel), "");

    static SplitBar() => AffectsRender<SplitBar>(MinePartProperty, MineLabelProperty, PartnerLabelProperty);

    /// <summary>The part of the bar that is "me", from 0 to 1.</summary>
    public double MinePart
    {
        get => GetValue(MinePartProperty);
        set => SetValue(MinePartProperty, value);
    }

    public string MineLabel
    {
        get => GetValue(MineLabelProperty);
        set => SetValue(MineLabelProperty, value);
    }

    public string PartnerLabel
    {
        get => GetValue(PartnerLabelProperty);
        set => SetValue(PartnerLabelProperty, value);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new ChartAutomationPeer(this);

    protected override Size MeasureOverride(Size availableSize) => new(0, BarHeight);

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        var split = Bounds.Width * MinePart;
        Part(context, new Rect(0, 0, split, BarHeight), "Accent", MineLabel);
        Part(context, new Rect(split, 0, Bounds.Width - split, BarHeight), "Violet", PartnerLabel);
    }

    // A label that does not fit its part is left out: the table has the amounts.
    private static void Part(DrawingContext context, Rect area, string colour, string label)
    {
        context.DrawRectangle(ChartParts.Resource(colour), null, area);
        var text = ChartParts.Label(label, ChartParts.Resource("Bg"), 13);
        if (text.Width + 8 <= area.Width)
        {
            context.DrawText(text, new Point(area.Center.X - (text.Width / 2), area.Center.Y - (text.Height / 2)));
        }
    }
}

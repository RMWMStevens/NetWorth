using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace NetWorth.App;

/// <summary>
/// A bar in a row: the part of the largest value that is filled, and a mark at the part the average
/// takes. The row's texts say the same, so a screen reader gets nothing from the bar.
/// </summary>
public sealed class ShareBar : Control
{
    private const double BarHeight = 10;
    private const double MarkWidth = 3;

    public static readonly StyledProperty<double> ValueProperty = AvaloniaProperty.Register<ShareBar, double>(nameof(Value));

    public static readonly StyledProperty<double?> MarkProperty = AvaloniaProperty.Register<ShareBar, double?>(nameof(Mark));

    static ShareBar() => AffectsRender<ShareBar>(ValueProperty, MarkProperty);

    /// <summary>The filled part, from 0 to 1.</summary>
    public double Value
    {
        get => GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    /// <summary>Where the mark sits, from 0 to 1, or null for no mark.</summary>
    public double? Mark
    {
        get => GetValue(MarkProperty);
        set => SetValue(MarkProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        var width = Bounds.Width;
        var top = (Bounds.Height - BarHeight) / 2;
        context.DrawRectangle(ChartParts.Resource("Raised"), null, new Rect(0, top, width, BarHeight));
        context.DrawRectangle(ChartParts.Resource("Accent"), null, new Rect(0, top, width * Value, BarHeight));
        if (Mark is { } mark)
        {
            var x = Math.Clamp((width * mark) - (MarkWidth / 2), 0, Math.Max(0, width - MarkWidth));
            context.DrawRectangle(ChartParts.Resource("Ink"), null, new Rect(x, top - 3, MarkWidth, BarHeight + 6));
        }
    }
}

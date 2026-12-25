using Avalonia;
using Avalonia.Controls;

namespace NetWorth.App;

/// <summary>
/// The header row of a MoreInfo: the header, the (i) button right after it, and what trails at the
/// right edge. The header takes the width it needs, at most the row minus the button and what
/// trails, so a long line wraps instead of running off. After a title the row stays as high as the
/// title and the button overflows it; on a line of its own and at a field the row is at least as
/// high as the button. The children are, in order: the header presenter, the button slot, the
/// trailing presenter.
/// </summary>
public sealed class MoreInfoHeaderRow : Panel
{
    public static readonly StyledProperty<MorePlacement> PlacementProperty =
        AvaloniaProperty.Register<MoreInfoHeaderRow, MorePlacement>(nameof(Placement));

    static MoreInfoHeaderRow()
    {
        PlacementProperty.Changed.AddClassHandler<MoreInfoHeaderRow>((row, _) => row.InvalidateMeasure());
    }

    public MorePlacement Placement { get => GetValue(PlacementProperty); set => SetValue(PlacementProperty, value); }

    protected override Size MeasureOverride(Size availableSize)
    {
        var header = Children[0];
        var button = Children[1];
        var trailing = Children[2];
        var field = Placement == MorePlacement.Field;

        var trailingSize = new Size();
        if (!field && trailing.IsVisible)
        {
            trailing.Measure(availableSize);
            trailingSize = trailing.DesiredSize;
        }

        var buttonSize = new Size();
        if (button.IsVisible)
        {
            button.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            buttonSize = button.DesiredSize;
        }

        // The header gets the row minus the button and what trails, so a long line wraps instead of
        // running off; at a field it takes the row and the button stands at its right.
        var headerWidth = Math.Max(0, availableSize.Width - buttonSize.Width - trailingSize.Width);
        header.Measure(new Size(headerWidth, double.PositiveInfinity));

        // After a title the row stays as high as the title, and the button overflows it.
        var height = Placement == MorePlacement.Title
            ? header.DesiredSize.Height
            : Math.Max(header.DesiredSize.Height, buttonSize.Height);
        if (!field)
        {
            height = Math.Max(height, trailingSize.Height);
        }

        var width = header.DesiredSize.Width + buttonSize.Width + trailingSize.Width;
        return new Size(double.IsInfinity(availableSize.Width) ? width : Math.Min(width, availableSize.Width), height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var header = Children[0];
        var button = Children[1];
        var trailing = Children[2];
        var field = Placement == MorePlacement.Field;

        var trailingWidth = !field && trailing.IsVisible ? trailing.DesiredSize.Width : 0;
        var buttonWidth = button.IsVisible ? button.DesiredSize.Width : 0;
        var headerWidth = field
            ? Math.Max(0, finalSize.Width - buttonWidth)
            : Math.Min(header.DesiredSize.Width, Math.Max(0, finalSize.Width - buttonWidth - trailingWidth));

        header.Arrange(new Rect(0, 0, headerWidth, finalSize.Height));
        if (button.IsVisible)
        {
            button.Arrange(new Rect(headerWidth, 0, buttonWidth, finalSize.Height));
        }
        if (trailingWidth > 0)
        {
            trailing.Arrange(new Rect(finalSize.Width - trailingWidth, 0, trailingWidth, finalSize.Height));
        }

        return finalSize;
    }
}

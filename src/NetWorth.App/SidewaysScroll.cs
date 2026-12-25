using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;

namespace NetWorth.App;

/// <summary>Lets the left and right arrow keys scroll a focused table sideways.</summary>
public sealed class SidewaysScroll : AvaloniaObject
{
    private const double Step = 80;

    public static readonly AttachedProperty<bool> ArrowKeysProperty =
        AvaloniaProperty.RegisterAttached<SidewaysScroll, ScrollViewer, bool>("ArrowKeys");

    static SidewaysScroll() =>
        ArrowKeysProperty.Changed.AddClassHandler<ScrollViewer>((scroll, args) =>
        {
            scroll.KeyDown -= Scroll;
            if (args.NewValue is true)
                scroll.KeyDown += Scroll;
        });

    public static bool GetArrowKeys(ScrollViewer scroll) => scroll.GetValue(ArrowKeysProperty);

    public static void SetArrowKeys(ScrollViewer scroll, bool value) => scroll.SetValue(ArrowKeysProperty, value);

    // A ScrollViewer does nothing with the arrow keys by itself.
    private static void Scroll(object? sender, KeyEventArgs e)
    {
        var step = e.Key switch { Key.Right => Step, Key.Left => -Step, _ => 0 };
        if (step == 0 || sender is not ScrollViewer scroll)
            return;

        var furthest = Math.Max(0, scroll.Extent.Width - scroll.Viewport.Width);
        scroll.Offset = scroll.Offset.WithX(Math.Clamp(scroll.Offset.X + step, 0, furthest));
        e.Handled = true;
    }
}

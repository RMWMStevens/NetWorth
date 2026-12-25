using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Styling;

namespace NetWorth.Tests;

/// <summary>The pixels of a captured frame: how many carry one colour inside an area, and the Accent colour.</summary>
internal static class FramePixels
{
    public static Color AccentColor() => ColorOf("Accent");

    public static Color ColorOf(string key)
    {
        Assert.True(Application.Current!.TryGetResource(key, ThemeVariant.Dark, out var value), $"No colour {key}");
        return ((ISolidColorBrush)value!).Color;
    }

    // The number of pixels inside the area (in dip, scaled to the frame) that carry the colour.
    public static int Count(Bitmap frame, Rect area, Color color)
    {
        using var copy = new WriteableBitmap(frame.PixelSize, frame.Dpi, PixelFormat.Bgra8888, AlphaFormat.Premul);
        using var locked = copy.Lock();
        frame.CopyPixels(locked);
        var bytes = new byte[locked.RowBytes * locked.Size.Height];
        Marshal.Copy(locked.Address, bytes, 0, bytes.Length);
        var scale = frame.Dpi.X / 96.0;
        var count = 0;
        for (var y = (int)(area.Y * scale); y < Math.Min((int)Math.Ceiling(area.Bottom * scale), locked.Size.Height); y++)
        {
            for (var x = (int)(area.X * scale); x < Math.Min((int)Math.Ceiling(area.Right * scale), locked.Size.Width); x++)
            {
                var offset = (y * locked.RowBytes) + (x * 4);
                if (bytes[offset + 3] > 200
                    && Math.Abs(bytes[offset + 2] - color.R) <= 3
                    && Math.Abs(bytes[offset + 1] - color.G) <= 3
                    && Math.Abs(bytes[offset] - color.B) <= 3)
                {
                    count++;
                }
            }
        }

        return count;
    }
}

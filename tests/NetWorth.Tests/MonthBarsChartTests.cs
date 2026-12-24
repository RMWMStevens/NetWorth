using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using NetWorth.App;

namespace NetWorth.Tests;

/// <summary>The bar chart's pixels.</summary>
public class MonthBarsChartTests
{
    // A month with more back than spent is below zero: its bar hangs under the zero line.
    [AvaloniaFact]
    public void Chart_DrawsABarBelowZero()
    {
        var chart = new MonthBarsChart { Bars = [new MonthBar("2026-01", 10_000), new MonthBar("2026-02", -10_000)] };
        var window = new Window { Width = 800, Height = 300, Content = chart };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
            using var frame = window.CaptureRenderedFrame();
            Assert.NotNull(frame);

            var origin = chart.TranslatePoint(new Point(0, 0), window)!.Value;
            var bounds = chart.Bounds;
            // The second month's half of the plot, under the middle: zero sits halfway up.
            var plotHeight = bounds.Height - ChartParts.LabelHeight - ChartParts.TopPadding;
            var plotWidth = bounds.Width - ChartParts.LabelWidth - ChartParts.RightPadding;
            var below = new Rect(
                origin.X + ChartParts.LabelWidth + (plotWidth / 2),
                origin.Y + ChartParts.TopPadding + (plotHeight / 2) + 4,
                plotWidth / 2,
                (plotHeight / 2) - 4);

            var pixels = FramePixels.Count(frame, below, FramePixels.AccentColor());
            Assert.True(pixels > 100, $"only {pixels} accent pixels under the zero line");
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }
}

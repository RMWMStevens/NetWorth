using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;

namespace NetWorth.App;

// A screen reader gets a chart as an image with its name; the same numbers sit in a table next to
// it, so the chart itself draws no text to read.
internal sealed class ChartAutomationPeer(Control chart) : ControlAutomationPeer(chart)
{
    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Image;

    protected override string? GetNameCore() => AutomationProperties.GetName(Owner);
}

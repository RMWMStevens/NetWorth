using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;

namespace NetWorth.App;

// A screen reader gets a chart as an image with its name; the numbers it needs are in that name or
// in a table next to the chart.
internal sealed class ChartAutomationPeer(Control chart) : ControlAutomationPeer(chart)
{
    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Image;

    protected override string? GetNameCore() => AutomationProperties.GetName(Owner);
}

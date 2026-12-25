using Avalonia.Automation.Peers;
using Avalonia.Controls.Primitives;

namespace NetWorth.App;

/// <summary>The (i) button: a toggle that opens or closes its own text. A screen reader hears it expanded or collapsed.</summary>
public sealed class MoreInfoButton : ToggleButton
{
    protected override AutomationPeer OnCreateAutomationPeer() => new MoreInfoButtonAutomationPeer(this);
}

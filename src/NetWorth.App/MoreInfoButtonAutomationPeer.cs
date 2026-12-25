using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;

namespace NetWorth.App;

// A screen reader hears the (i) as a button that is expanded or collapsed; its name says what it is about.
internal sealed class MoreInfoButtonAutomationPeer(MoreInfoButton owner) : ControlAutomationPeer(owner), IExpandCollapseProvider, IInvokeProvider
{
    public ExpandCollapseState ExpandCollapseState => owner.IsChecked == true ? ExpandCollapseState.Expanded : ExpandCollapseState.Collapsed;

    public bool ShowsMenu => false;

    public void Expand() => owner.IsChecked = true;

    public void Collapse() => owner.IsChecked = false;

    public void Invoke() => owner.IsChecked = owner.IsChecked != true;

    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Button;

    protected override string? GetNameCore() => AutomationProperties.GetName(Owner);
}

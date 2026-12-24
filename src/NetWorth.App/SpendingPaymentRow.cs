namespace NetWorth.App;

/// <summary>One payment of the picked category on the Spending screen.</summary>
public sealed record SpendingPaymentRow(string Date, string Payee, string Account, string Amount)
{
    /// <summary>The name a screen reader announces for the row.</summary>
    public string AutomationName => $"{Date}, {Payee}, {Account}, {Amount}";
}

namespace NetWorth.App;

/// <summary>One payment of the picked category on the Spending screen.</summary>
public sealed record SpendingPaymentRow(string Date, string Payee, string Account, string Amount);

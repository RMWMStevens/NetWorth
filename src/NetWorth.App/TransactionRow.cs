using NetWorth.Lib;

namespace NetWorth.App;

/// <summary>One row of the Transactions table: the drawn texts and the data a correction needs.</summary>
public sealed record TransactionRow(
    long Id,
    long AccountId,
    string Date,
    string Payee,
    string Account,
    string Category,
    string Why,
    string Amount,
    DateOnly BookingDate,
    PaymentFields Fields,
    Category? CurrentCategory,
    bool HasSavedCategory,
    bool OwnByIban)
{
    /// <summary>The name a screen reader announces for the row: date, payee, category and amount.</summary>
    public string AutomationName => $"{Date}, {Payee}, {Category}, {Amount}";
}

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
    Category? CurrentCategory);

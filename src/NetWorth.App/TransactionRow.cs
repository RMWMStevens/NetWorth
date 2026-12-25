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
    bool OwnByIban,
    double? Sure)
{
    /// <summary>Whether the category is a suggestion nobody has answered.</summary>
    public bool IsSuggestion => Sure is not null;

    /// <summary>How sure the classifier is, as a percentage; empty without a suggestion.</summary>
    public string SureText => Sure is { } sure ? $"{(int)Math.Round(sure * 100, MidpointRounding.AwayFromZero)}%" : "";

    /// <summary>The name a screen reader announces for the row: date, payee, category and amount.</summary>
    public string AutomationName => $"{Date}, {Payee}, {Category}, {Amount}";

    /// <summary>The same for the list of waiting payments, with how sure the suggestion is.</summary>
    public string WaitingAutomationName => $"{AutomationName}, {SureText}";
}

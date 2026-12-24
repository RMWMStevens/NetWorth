using NetWorth.DAL;
using NetWorth.Lib;

namespace NetWorth.App;

/// <summary>A payment under the filters, with its category and the part of its amount the person filter counts.</summary>
public sealed record CategorizedPayment(
    Account Account,
    Transaction Transaction,
    PaymentFields Fields,
    Categorization Categorization,
    long AmountCents);

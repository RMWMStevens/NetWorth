using System.Globalization;

namespace NetWorth.Lib;

/// <summary>One stored payment, as the balance check reads it.</summary>
public sealed record BalanceRow(DateOnly Date, long AmountCents, long? BalanceAfterCents, long? Sequence, long Id)
{
    /// <summary>The sequence number of a Volgnr value, null when it is absent or not a number.</summary>
    public static long? SequenceOf(string? volgnr) =>
        volgnr is not null && long.TryParse(volgnr, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : null;
}

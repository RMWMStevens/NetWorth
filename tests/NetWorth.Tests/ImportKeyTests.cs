using NetWorth.Lib;

namespace NetWorth.Tests;

/// <summary>The dedup key of R3: the sequence number, or a content hash with a counter for equal rows.</summary>
public sealed class ImportKeyTests
{
    private static RabobankRow Row(string? volgnr, long amountCents, string? description = null) => new()
    {
        Iban = "NL00TEST0000000001",
        Currency = "EUR",
        Volgnr = volgnr,
        BookingDate = new DateOnly(2026, 1, 2),
        AmountCents = amountCents,
        BalanceAfterCents = 1000,
        Description = description,
    };

    [Fact]
    public void Assign_WithVolgnr_UsesTheSequenceNumberAsTheKey()
    {
        var keyed = ImportKey.Assign([Row("42", 100)], AccountLevel.Everything);

        Assert.Equal("V:42", keyed[0].DedupKey);
    }

    [Fact]
    public void Assign_WithoutVolgnr_UsesAHashWithACounterForEqualRows()
    {
        var keyed = ImportKey.Assign([Row(null, 100), Row(null, 100), Row(null, 200)], AccountLevel.Everything);

        Assert.StartsWith("H:", keyed[0].DedupKey, StringComparison.Ordinal);
        Assert.EndsWith("#1", keyed[0].DedupKey, StringComparison.Ordinal);
        Assert.EndsWith("#2", keyed[1].DedupKey, StringComparison.Ordinal);
        Assert.EndsWith("#1", keyed[2].DedupKey, StringComparison.Ordinal);
        Assert.Equal(keyed[0].ContentHash, keyed[1].ContentHash);
        Assert.NotEqual(keyed[0].ContentHash, keyed[2].ContentHash);
        Assert.NotEqual(keyed[0].DedupKey, keyed[1].DedupKey);
    }

    [Fact]
    public void Assign_SameContentInAnotherOrder_GivesTheSameKeys()
    {
        var first = ImportKey.Assign([Row(null, 100), Row(null, 200)], AccountLevel.Everything);
        var second = ImportKey.Assign([Row(null, 200), Row(null, 100)], AccountLevel.Everything);

        Assert.Equal(
            first.Select(row => row.DedupKey).OrderBy(key => key, StringComparer.Ordinal),
            second.Select(row => row.DedupKey).OrderBy(key => key, StringComparer.Ordinal));
    }

    [Fact]
    public void Assign_AtAmountsAndCategories_IgnoresTheHiddenTextInTheHash()
    {
        var one = Row(null, 100, "een");
        var two = Row(null, 100, "twee");

        var everything = ImportKey.Assign([one, two], AccountLevel.Everything);
        Assert.NotEqual(everything[0].ContentHash, everything[1].ContentHash);

        var reduced = ImportKey.Assign([one, two], AccountLevel.AmountsAndCategories);
        Assert.Equal(reduced[0].ContentHash, reduced[1].ContentHash);
    }
}

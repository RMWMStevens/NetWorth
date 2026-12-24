using NetWorth.Lib;

namespace NetWorth.Tests;

/// <summary>R12: the two sides of an own transfer are linked, and a row sits in at most one pair.</summary>
public sealed class OwnTransferLinksTests
{
    private static readonly Dictionary<long, string> Accounts = new()
    {
        [1] = Ibans.KeyOf("NL00TEST0000000001"),
        [2] = Ibans.KeyOf("NL00TEST0000000002"),
    };

    private static OwnTransferRow Row(long id, long accountId, long cents, int day, string? counterparty) =>
        new(id, accountId, cents, new DateOnly(2026, 1, day), counterparty);

    [Fact]
    public void Pair_WithTwoSidesThatPointAtEachOther_LinksThem()
    {
        var rows = new List<OwnTransferRow>
        {
            Row(1, 1, -1000, 5, "NL00TEST0000000002"),
            Row(2, 2, 1000, 5, "NL00TEST0000000001"),
        };

        var pairs = OwnTransferLinks.Pair(rows, Accounts);

        Assert.Equal(new List<(long, long)> { (1, 2) }, pairs);
    }

    [Fact]
    public void Pair_WithAnotherAmount_LeavesBothUnpaired()
    {
        var rows = new List<OwnTransferRow>
        {
            Row(1, 1, -1000, 5, "NL00TEST0000000002"),
            Row(2, 2, 900, 5, "NL00TEST0000000001"),
        };

        Assert.Empty(OwnTransferLinks.Pair(rows, Accounts));
    }

    [Fact]
    public void Pair_WithAPaymentToSomeoneElse_LeavesItUnpaired()
    {
        var rows = new List<OwnTransferRow>
        {
            Row(1, 1, -1000, 5, "NL00TEST0000000009"),
            Row(2, 2, 1000, 5, "NL00TEST0000000001"),
        };

        Assert.Empty(OwnTransferLinks.Pair(rows, Accounts));
    }

    [Fact]
    public void Pair_WithAMonthlyRepeat_PairsEachRowWithTheNearestDate()
    {
        var rows = new List<OwnTransferRow>
        {
            Row(1, 1, -1000, 5, "NL00TEST0000000002"),
            Row(2, 2, 1000, 5, "NL00TEST0000000001"),
            Row(3, 1, -1000, 6, "NL00TEST0000000002"),
            Row(4, 2, 1000, 20, "NL00TEST0000000001"),
        };

        var pairs = OwnTransferLinks.Pair(rows, Accounts);

        // The two sides of day 5 pair together; the later sides pair with each other, each row in
        // one pair only.
        Assert.Equal(new List<(long, long)> { (1, 2), (3, 4) }, pairs);
    }
}

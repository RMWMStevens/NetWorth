using NetWorth.Lib;

namespace NetWorth.Tests;

/// <summary>Whose file it is, worked out from its content: an IBAN before a name, a joint account proves nothing.</summary>
public sealed class OwnerProofsTests
{
    private static readonly Dictionary<string, AccountOwner> OnePerson = new() { [Ibans.KeyOf(FakeData.Account(1))] = AccountOwner.Me };

    private static ImportRow Row(string? counterpartyIban = null, string? counterpartyName = null, string description = "TRANSFER_INBOUND") =>
        new()
        {
            Iban = TradeRepublicCsvReader.AccountName,
            Currency = "EUR",
            BookingDate = new DateOnly(2026, 1, 10),
            AmountCents = 10_000,
            CounterpartyIban = counterpartyIban,
            CounterpartyName = counterpartyName,
            Description = description,
        };

    [Fact]
    public void OfRows_WithAnIbanOfOnePerson_ProvesThatPerson()
    {
        var proof = OwnerProofs.OfRows([Row(counterpartyIban: FakeData.Account(1))], OnePerson, new Dictionary<string, HashSet<AccountOwner>>());

        Assert.Equal(AccountOwner.Me, proof.Owner);
        Assert.Equal(Ibans.KeyOf(FakeData.Account(1)), proof.Iban);
    }

    [Fact]
    public void OfRows_WithAnIbanInTheDescription_ProvesThatPerson()
    {
        // The counterparty columns are empty; the IBAN sits in the description.
        var proof = OwnerProofs.OfRows([Row(description: $"TRANSFER_INBOUND: From {FakeData.Account(1)}")], OnePerson, new Dictionary<string, HashSet<AccountOwner>>());

        Assert.Equal(AccountOwner.Me, proof.Owner);
        Assert.Equal(Ibans.KeyOf(FakeData.Account(1)), proof.Iban);
    }

    [Fact]
    public void OfRows_WithIbansOfTwoPeople_ProvesNothing()
    {
        var twoPeople = new Dictionary<string, AccountOwner>
        {
            [Ibans.KeyOf(FakeData.Account(1))] = AccountOwner.Me,
            [Ibans.KeyOf(FakeData.Account(2))] = AccountOwner.Partner,
        };

        var proof = OwnerProofs.OfRows(
            [Row(counterpartyIban: FakeData.Account(1)), Row(counterpartyIban: FakeData.Account(2))],
            twoPeople,
            new Dictionary<string, HashSet<AccountOwner>>());

        Assert.Null(proof.Owner);
        Assert.Null(proof.Iban);
    }

    [Fact]
    public void OfRows_AnIbanGoesBeforeAName()
    {
        var knownNames = new Dictionary<string, HashSet<AccountOwner>> { [OwnerProofs.NameKey("S. Voorbeeld")] = [AccountOwner.Partner] };

        var proof = OwnerProofs.OfRows(
            [Row(counterpartyIban: FakeData.Account(1), counterpartyName: "S. Voorbeeld")],
            OnePerson,
            knownNames);

        Assert.Equal(AccountOwner.Me, proof.Owner);
        Assert.Equal(Ibans.KeyOf(FakeData.Account(1)), proof.Iban);
    }

    [Fact]
    public void OfRows_WithTheMostUsedNameKnownForOnePerson_ProvesByName()
    {
        var knownNames = new Dictionary<string, HashSet<AccountOwner>> { [OwnerProofs.NameKey("S. Voorbeeld")] = [AccountOwner.Partner] };

        var proof = OwnerProofs.OfRows(
            [Row(counterpartyName: "S. Voorbeeld"), Row(counterpartyName: "S. Voorbeeld"), Row(counterpartyName: "Iemand Anders")],
            new Dictionary<string, AccountOwner>(),
            knownNames);

        Assert.Equal(AccountOwner.Partner, proof.Owner);
        Assert.Null(proof.Iban);
        Assert.Equal("S. Voorbeeld", proof.Name);
    }

    [Fact]
    public void OfRows_WithANameKnownForBothPeople_ProvesNothingButShowsTheName()
    {
        var knownNames = new Dictionary<string, HashSet<AccountOwner>>
        {
            [OwnerProofs.NameKey("S. Voorbeeld")] = [AccountOwner.Me, AccountOwner.Partner],
        };

        var proof = OwnerProofs.OfRows([Row(counterpartyName: "S. Voorbeeld")], new Dictionary<string, AccountOwner>(), knownNames);

        Assert.Null(proof.Owner);
        Assert.Equal("S. Voorbeeld", proof.Name);
    }

    [Fact]
    public void OfRows_WithoutProof_ReportsTheNameFound()
    {
        var proof = OwnerProofs.OfRows([Row(counterpartyName: "Onbekend Voorbeeld")], OnePerson, new Dictionary<string, HashSet<AccountOwner>>());

        Assert.Null(proof.Owner);
        Assert.Equal("Onbekend Voorbeeld", proof.Name);
    }

    [Fact]
    public void OfRows_WithATradeAndADirectDebit_ProvesNothing()
    {
        // A trade names its fund, a direct debit its creditor: neither is a holder of an account.
        var knownNames = new Dictionary<string, HashSet<AccountOwner>> { [OwnerProofs.NameKey("Fonds Voorbeeld")] = [AccountOwner.Me] };

        var proof = OwnerProofs.OfRows(
            [
                Row(counterpartyName: "Fonds Voorbeeld", description: "BUY: Fonds Voorbeeld"),
                Row(counterpartyIban: FakeData.Account(1), description: "TRANSFER_DIRECT_DEBIT_INBOUND"),
            ],
            OnePerson,
            knownNames);

        Assert.Equal(new OwnerProof(null, null, null), proof);
    }

    [Fact]
    public void OfRows_WithASpacedIbanColumn_ProvesThatPerson()
    {
        var spaced = string.Join(' ', FakeData.Account(1).Chunk(4).Select(part => new string(part)));

        var proof = OwnerProofs.OfRows([Row(counterpartyIban: spaced)], OnePerson, new Dictionary<string, HashSet<AccountOwner>>());

        Assert.Equal(AccountOwner.Me, proof.Owner);
    }

    [Fact]
    public void OfPaymentsTo_WithANameKnownForOnePerson_ProvesThatPerson()
    {
        var knownNames = new Dictionary<string, HashSet<AccountOwner>> { [OwnerProofs.NameKey("Partner Voorbeeld")] = [AccountOwner.Partner] };

        var proof = OwnerProofs.OfPaymentsTo(["Partner Voorbeeld", "Partner Voorbeeld", null], knownNames);

        Assert.Equal(AccountOwner.Partner, proof.Owner);
        Assert.Equal("Partner Voorbeeld", proof.Name);
    }

    [Fact]
    public void NameKey_IgnoresCaseDotsAndSpaces()
    {
        Assert.Equal(OwnerProofs.NameKey("S. Voorbeeld"), OwnerProofs.NameKey("s voorbeeld"));
        Assert.NotEqual(OwnerProofs.NameKey("S. Voorbeeld"), OwnerProofs.NameKey("S. Andere"));
    }

    [Fact]
    public void IbanKeysIn_FindsAnIbanInAText()
    {
        Assert.Equal([Ibans.KeyOf(FakeData.Account(1))], OwnerProofs.IbanKeysIn($"From {FakeData.Account(1)} thanks").ToList());
        Assert.Empty(OwnerProofs.IbanKeysIn("no iban here"));
        Assert.Empty(OwnerProofs.IbanKeysIn(null));
    }
}

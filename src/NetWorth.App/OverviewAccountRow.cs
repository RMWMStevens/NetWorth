using NetWorth.Lib;

namespace NetWorth.App;

/// <summary>One account in the overview table: its IBAN, owner, how far the data goes and its balance with the filter's share.</summary>
public sealed class OverviewAccountRow
{
    private readonly Func<Texts> _texts;

    public OverviewAccountRow(string iban, AccountOwner owner, string dataUpTo, long? balanceCents, double share, Func<Texts> texts)
    {
        Iban = iban;
        Owner = owner;
        DataUpTo = dataUpTo;
        _texts = texts;
        Balance = balanceCents is { } cents
            ? AmountText.Euros((long)Math.Round(share * cents, MidpointRounding.AwayFromZero), withCents: true)
            : "-";
    }

    public string Iban { get; }

    public AccountOwner Owner { get; }

    public string OwnerName => Owner switch
    {
        AccountOwner.Me => _texts().OwnerMe,
        AccountOwner.Partner => _texts().OwnerPartner,
        AccountOwner.Both => _texts().OwnerBoth,
        _ => throw new ArgumentOutOfRangeException(nameof(Owner), Owner, "An owner without a name."),
    };

    public string DataUpTo { get; }

    public string Balance { get; }
}

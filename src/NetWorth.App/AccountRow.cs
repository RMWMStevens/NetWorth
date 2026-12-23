using NetWorth.DAL;
using NetWorth.Lib;

namespace NetWorth.App;

/// <summary>One account in the Household list, with its owner and level in the words of the current language.</summary>
public sealed class AccountRow
{
    private readonly Func<Texts> _texts;

    public AccountRow(Account account, Func<Texts> texts)
    {
        Account = account;
        _texts = texts;
    }

    public Account Account { get; }

    public long Id => Account.Id;

    public string DisplayLine => $"{Account.Iban} ({Account.Currency}), {OwnerName}, {LevelName}";

    public string OwnerName => NameOf(Account.Owner);

    public string LevelName => NameOf(Account.Level);

    private string NameOf(AccountOwner owner) => owner switch
    {
        AccountOwner.Me => _texts().OwnerMe,
        AccountOwner.Partner => _texts().OwnerPartner,
        AccountOwner.Both => _texts().OwnerBoth,
        _ => throw new ArgumentOutOfRangeException(nameof(owner), owner, "An owner without a name."),
    };

    private string NameOf(AccountLevel level) => level switch
    {
        AccountLevel.Everything => _texts().LevelEverything,
        AccountLevel.AmountsAndCategories => _texts().LevelAmountsAndCategories,
        AccountLevel.BalancesOnly => _texts().LevelBalancesOnly,
        _ => throw new ArgumentOutOfRangeException(nameof(level), level, "A level without a name."),
    };
}

using NetWorth.DAL;
using NetWorth.Lib;

namespace NetWorth.App;

/// <summary>One account in the Household list, with its owner and level in the words of the current language.</summary>
public sealed class AccountRow
{
    private readonly Func<Texts> _texts;

    private readonly DateOnly _today;
    private readonly DateOnly? _from;
    private readonly DateOnly? _upTo;

    public AccountRow(Account account, Func<Texts> texts, (DateOnly? From, DateOnly? UpTo) data, DateOnly today)
    {
        Account = account;
        _texts = texts;
        (_from, _upTo) = data;
        _today = today;
    }

    public Account Account { get; }

    public long Id => Account.Id;

    public (DateOnly? From, DateOnly? UpTo) Data => (_from, _upTo);

    // Two currencies under one IBAN would otherwise read the same.
    public string Name => Account.Currency == "EUR" ? Account.DisplayName() : $"{Account.DisplayName()} ({Account.Currency})";

    public string Iban => DisplayText.Iban(Account.Iban);

    public string BankName => AccountNames.NameOf(Account.Bank);

    public string KindName => Account.Bank == Bank.TradeRepublic ? _texts().KindInvestments
        : Account.Kind == AccountKind.Savings ? _texts().KindSavings
        : _texts().KindCurrent;

    public string DataFrom => _from is { } from ? DisplayText.Date(from, _today) : "-";

    public string DataUpTo => _upTo is { } upTo ? DisplayText.Date(upTo, _today) : "-";

    /// <summary>What a screen reader says for the row.</summary>
    public string AutomationName =>
        $"{Name}, {Iban}, {BankName}, {KindName}, {OwnerName}, {LevelName}, {_texts().DataFrom} {DataFrom}, {_texts().DataUpTo} {DataUpTo}";

    public string OwnerName => Account.Owner.NameIn(_texts());

    public string LevelName => NameOf(Account.Level);

    private string NameOf(AccountLevel level) => level switch
    {
        AccountLevel.Everything => _texts().LevelEverything,
        AccountLevel.AmountsAndCategories => _texts().LevelAmountsAndCategories,
        AccountLevel.BalancesOnly => _texts().LevelBalancesOnly,
        _ => throw new ArgumentOutOfRangeException(nameof(level), level, "A level without a name."),
    };
}

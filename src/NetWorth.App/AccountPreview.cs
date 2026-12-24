using System.ComponentModel;
using System.Globalization;
using NetWorth.Lib;

namespace NetWorth.App;

/// <summary>
/// One account in the import preview: what the picked files hold for it, and for a new account the
/// chosen owner and level. A Trade Republic file names no account, so each such file has its own
/// entry and asks whose it is.
/// </summary>
public sealed class AccountPreview : INotifyPropertyChanged
{
    private readonly Func<Texts> _texts;
    private int _ownerIndex;
    private int _levelIndex;
    private bool _levelAskedAbove;

    public AccountPreview(AccountKey account, Func<Texts> texts)
    {
        Account = account;
        _texts = texts;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public AccountKey Account { get; }

    public int Rows { get; set; }

    /// <summary>Whether the owner is asked: the file brings an account the app cannot tell yet.</summary>
    public bool IsNew { get; set; }

    /// <summary>The path of a Trade Republic file, null for a Rabobank account.</summary>
    public string? TradeRepublicPath { get; init; }

    /// <summary>Who has a Trade Republic account already; its level is kept.</summary>
    public IReadOnlySet<AccountOwner> OwnersWithAccount { get; init; } = new HashSet<AccountOwner>();

    public bool AsksLevel => IsNew && !LevelAskedAbove && !OwnersWithAccount.Contains(Owner);

    /// <summary>Whether an earlier file of the pick asks the level of this owner's new Trade Republic account.</summary>
    public bool LevelAskedAbove
    {
        get => _levelAskedAbove;
        set
        {
            _levelAskedAbove = value;
            Changed(nameof(AsksLevel));
        }
    }

    public string NewAccountText => OwnersWithAccount.Count > 0 ? Texts.TradeRepublicWhose : Texts.NewAccount;

    public Texts Texts => _texts();

    public string Summary => TradeRepublicPath is { } path
        ? string.Create(CultureInfo.InvariantCulture, $"{Path.GetFileName(path)}: {Account.Iban} ({Account.Currency}), {string.Format(Texts.RowsCount, Rows)}")
        : string.Create(CultureInfo.InvariantCulture, $"{Account.Iban} ({Account.Currency}): {string.Format(Texts.RowsCount, Rows)}");

    public IReadOnlyList<string> OwnerNames => [Texts.OwnerMe, Texts.OwnerPartner, Texts.OwnerBoth];

    public IReadOnlyList<string> LevelNames => [Texts.LevelEverything, Texts.LevelAmountsAndCategories, Texts.LevelBalancesOnly];

    // The screen reader reads these names; with several new accounts the IBAN says which one.
    public string OwnerBoxName => string.Create(CultureInfo.InvariantCulture, $"{Texts.OwnerLabel} ({Account.Iban})");

    public string LevelBoxName => string.Create(CultureInfo.InvariantCulture, $"{Texts.LevelLabel} ({Account.Iban})");

    public int OwnerIndex
    {
        get => _ownerIndex;
        set
        {
            // The combo box reports -1 while its list is replaced (a language switch); keep the value.
            if (value < 0)
                return;

            _ownerIndex = value;
            Changed(nameof(OwnerIndex));
            Changed(nameof(AsksLevel));
        }
    }

    public int LevelIndex
    {
        get => _levelIndex;
        set
        {
            // The combo box reports -1 while its list is replaced (a language switch); keep the value.
            if (value < 0)
                return;

            _levelIndex = value;
            Changed(nameof(LevelIndex));
        }
    }

    public AccountOwner Owner => (AccountOwner)_ownerIndex;

    public AccountLevel Level => (AccountLevel)_levelIndex;

    /// <summary>Re-reads every text after a language switch.</summary>
    public void RefreshTexts()
    {
        Changed(nameof(Texts));
        Changed(nameof(Summary));
        Changed(nameof(NewAccountText));
        Changed(nameof(OwnerNames));
        Changed(nameof(LevelNames));
        Changed(nameof(OwnerBoxName));
        Changed(nameof(LevelBoxName));
        // The new name lists clear the combo boxes; push the kept indices back into them.
        Changed(nameof(OwnerIndex));
        Changed(nameof(LevelIndex));
    }

    private void Changed(string property) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
}

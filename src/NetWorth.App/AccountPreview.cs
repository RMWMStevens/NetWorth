using System.ComponentModel;
using System.Globalization;
using NetWorth.Lib;

namespace NetWorth.App;

/// <summary>
/// One account in the import preview: what the picked files hold for it, and for a new account the
/// chosen owner and level. A Trade Republic file names no account, so each such file has its own
/// entry and asks whose it is. The owner starts unchosen: nothing is filled in until the file proves
/// an owner or the user chooses one.
/// </summary>
public sealed class AccountPreview : INotifyPropertyChanged
{
    private readonly Func<Texts> _texts;
    private int _ownerIndex;
    private int _levelIndex;
    private bool _levelAskedAbove;
    private string? _note;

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

    /// <summary>Whether a stored account already holds a row of this Trade Republic file.</summary>
    public bool HeldByAccount { get; init; }

    /// <summary>What the file proves about its owner, read from its content; null for a Rabobank account that exists already.</summary>
    public OwnerProof? Proof { get; set; }

    /// <summary>The reason on the screen: why the owner is filled in, or what the app found.</summary>
    public string? Note
    {
        get => _note;
        set
        {
            if (value == _note)
                return;

            _note = value;
            Changed(nameof(Note));
            Changed(nameof(HasNote));
        }
    }

    public bool HasNote => Note is not null;

    /// <summary>The file name or IBAN that names this preview in a text.</summary>
    public string PreviewName => TradeRepublicPath is { } path ? Path.GetFileName(path) : Account.Iban;

    public bool AsksLevel => IsNew && OwnerChosen && !LevelAskedAbove && !OwnersWithAccount.Contains(Owner);

    /// <summary>Whether an earlier file of the pick asks the level of this owner's new Trade Republic account.</summary>
    public bool LevelAskedAbove
    {
        get => _levelAskedAbove;
        set
        {
            if (value == _levelAskedAbove)
                return;

            _levelAskedAbove = value;
            Changed(nameof(AsksLevel));
        }
    }

    public string NewAccountText => OwnersWithAccount.Count > 0 ? Texts.TradeRepublicWhose : Texts.NewAccount;

    public Texts Texts => _texts();

    public string Summary => TradeRepublicPath is { } path
        ? string.Create(CultureInfo.InvariantCulture, $"{Path.GetFileName(path)}: {Account.Iban} ({Account.Currency}), {string.Format(Texts.RowsCount, Rows)}")
        : string.Create(CultureInfo.InvariantCulture, $"{Account.Iban} ({Account.Currency}): {string.Format(Texts.RowsCount, Rows)}");

    public IReadOnlyList<string> OwnerNames => [Texts.OwnerChoose, Texts.OwnerMe, Texts.OwnerPartner, Texts.OwnerBoth];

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
            if (value < 0 || value == _ownerIndex)
                return;

            _ownerIndex = value;
            Changed(nameof(OwnerIndex));
            Changed(nameof(OwnerChosen));
            Changed(nameof(AsksLevel));
        }
    }

    /// <summary>Whether an owner is chosen; index 0 is the "choose" line, not an owner.</summary>
    public bool OwnerChosen => _ownerIndex > 0;

    /// <summary>The chosen owner; valid only when <see cref="OwnerChosen"/> is true.</summary>
    public AccountOwner Owner => (AccountOwner)(_ownerIndex - 1);

    /// <summary>Chooses an owner, the way the combo box does.</summary>
    public void ChooseOwner(AccountOwner owner) => OwnerIndex = (int)owner + 1;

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
        Changed(nameof(PreviewName));
        // The new name lists clear the combo boxes; push the kept indices back into them.
        Changed(nameof(OwnerIndex));
        Changed(nameof(LevelIndex));
    }

    private void Changed(string property) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
}

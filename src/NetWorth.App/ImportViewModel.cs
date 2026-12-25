using System.ComponentModel;
using System.Globalization;
using NetWorth.DAL;
using NetWorth.Lib;

namespace NetWorth.App;

/// <summary>
/// The Import screen: drop or pick one or more bank CSV files, see per file and account what they
/// hold and what the import will do, choose the owner and the level for accounts that are new, and
/// run the import. The app works out whose file it is from its content and says why; without proof
/// nothing is filled in, and Import waits until every new account has an owner. A file that cannot
/// be read stays out of the import but shows as refused. The report is the same table with the owner,
/// the dates the data now covers, and "To look at": one entry per gap, missing IBAN or refused file.
/// </summary>
public sealed class ImportViewModel : INotifyPropertyChanged
{
    private readonly Func<VaultSession?> _session;
    private readonly Func<Texts> _texts;
    private readonly BankImporter _importer = new();
    private readonly TimeProvider _clock;
    private IReadOnlyList<string> _paths = [];
    private List<(string Path, BankFile File)> _files = [];
    private List<(string Path, Exception Error)> _refused = [];
    private Dictionary<(AccountKey Account, string? TradeRepublicPath), AccountPreview> _previews = [];
    private string? _error;
    private Exception? _lastError;
    private string? _lastErrorFile;
    private List<FileImportReport>? _lastReports;
    private string? _dataCovers;
    // Trade Republic previews that share a payment ask the owner once; the groups hold them.
    private List<HashSet<AccountPreview>> _linked = [];

    public ImportViewModel(Func<VaultSession?> session, Func<Texts> texts, TimeProvider? clock = null)
    {
        _session = session;
        _texts = texts;
        _clock = clock ?? TimeProvider.System;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>The report's button asks for the Overview screen.</summary>
    public event Action? ShowOverviewRequested;

    /// <summary>An entry's button asks for the Household screen on that account.</summary>
    public event Action<long>? FillIbanRequested;

    public Texts Texts => _texts();

    public IReadOnlyList<string> FileNames { get; private set; } = [];

    public IReadOnlyList<AccountPreview> Accounts { get; private set; } = [];

    /// <summary>The ready table: one row per file and account, with what the import will do.</summary>
    public IReadOnlyList<ImportTableRow> ReadyRows { get; private set; } = [];

    public bool HasPreview => _paths.Count > 0;

    public string ReadyTitle => string.Format(Texts.ReadyToImport, _paths.Count);

    /// <summary>The previews of the accounts that are new, each with its own block.</summary>
    public IReadOnlyList<AccountPreview> NewAccounts => Accounts.Where(preview => preview.IsNew).ToList();

    public string NewAccountsTitle => string.Format(Texts.NewAccountsTitle, NewAccounts.Count);

    /// <summary>How many transactions the import would add, over the rows that save payments.</summary>
    public int TotalNew => ReadyRows.Where(row => !row.Stopped && !row.NoPaymentsSaved).Sum(row => row.New);

    private bool HasBalanceOnlyRows => ReadyRows.Any(row => !row.Stopped && row.NoPaymentsSaved);

    private bool HasStoppedRows => ReadyRows.Any(row => row.Stopped);

    public string ImportButtonText => TotalNew > 0
        ? string.Format(Texts.ImportCount, TotalNew.ToString("N0", CultureInfo.CurrentCulture))
        : Texts.ImportButton;

    /// <summary>Import runs only when every new account has an owner and there is something to do.</summary>
    public bool CanImport => _paths.Count > 0
        && Accounts.All(preview => !preview.IsNew || preview.OwnerChosen)
        && (TotalNew > 0 || HasBalanceOnlyRows || HasStoppedRows);

    /// <summary>Why Import waits, naming the file or account that still needs an owner.</summary>
    public string? ImportHint
    {
        get
        {
            if (_paths.Count == 0 || CanImport)
            {
                return null;
            }

            var waiting = Accounts.FirstOrDefault(preview => preview.IsNew && !preview.OwnerChosen);
            return waiting is not null
                ? string.Format(Texts.ChooseOwnerFirst, waiting.PreviewName)
                : Texts.NothingNewToImport;
        }
    }

    public bool HasImportHint => ImportHint is not null;

    public string? Error
    {
        get => _error;
        private set
        {
            _error = value;
            Changed(nameof(Error));
            Changed(nameof(HasError));
        }
    }

    public bool HasError => Error is not null;

    /// <summary>The report table: the same rows as the ready table, now with the owner.</summary>
    public IReadOnlyList<ImportTableRow> ReportRows { get; private set; } = [];

    public IReadOnlyList<LookAtEntry> LookAtEntries { get; private set; } = [];

    public string ReportTitle { get; private set; } = "";

    public string ReportDate { get; private set; } = "";

    /// <summary>Whether anything was imported, so the report title shows its check.</summary>
    public bool HasImportedCheck { get; private set; }

    /// <summary>The dates the data now covers, over all accounts.</summary>
    public string? DataCovers => _dataCovers;

    public bool HasDataCovers => _dataCovers is not null;

    public bool HasLookAt => LookAtEntries.Count > 0;

    public bool HasReport => _lastReports is not null;

    /// <summary>The report's button opens the Overview screen.</summary>
    public void RequestOverview() => ShowOverviewRequested?.Invoke();

    /// <summary>An entry's button opens the Household screen on that account.</summary>
    public void RequestHousehold(long accountId) => FillIbanRequested?.Invoke(accountId);

    /// <summary>
    /// Reads the picked files and builds the preview. A file that cannot be read shows as refused
    /// and stays out of the import; when nothing can be read, the whole pick fails with its error.
    /// </summary>
    public void UseFiles(IReadOnlyList<string> paths)
    {
        Error = null;
        ClearReport();
        _lastError = null;
        _lastErrorFile = null;
        _linked = [];
        // A refused pick replaces the earlier one: clear it first, so a failure cannot leave the
        // earlier files active.
        _paths = [];
        _files = [];
        _refused = [];
        _previews = [];
        FileNames = [];
        Accounts = [];
        ReadyRows = [];
        Changed(nameof(FileNames));
        Changed(nameof(Accounts));
        Changed(nameof(ReadyRows));
        ChangedPreviewState();
        var session = _session();
        if (session is null || paths.Count == 0)
        {
            return;
        }

        // Read every file first, so a proof can see the whole pick.
        var files = new List<(string Path, BankFile File)>();
        var refused = new List<(string Path, Exception Error)>();
        foreach (var path in paths)
        {
            try
            {
                files.Add((path, _importer.Read(path)));
            }
            catch (Exception error)
            {
                refused.Add((path, error));
            }
        }

        if (files.Count == 0)
        {
            // Nothing can be read: the whole pick is refused, and the error names the file that caused it.
            _lastError = refused[0].Error;
            _lastErrorFile = Path.GetFileName(refused[0].Path);
            Error = TranslatedError();
            return;
        }

        try
        {
            var ownerByIban = ImportOwners.OwnerByIbanKey(session);
            var knownNames = ImportOwners.OwnersByNameKey(session);
            var previews = new Dictionary<(AccountKey Account, string? TradeRepublicPath), AccountPreview>();
            var names = new List<string>();
            var rowsByPath = new Dictionary<string, List<ImportRow>>();
            foreach (var (path, file) in files)
            {
                names.Add(Path.GetFileName(path));
                var tradeRepublicPath = file.Bank == Bank.TradeRepublic ? path : null;
                if (tradeRepublicPath is not null)
                {
                    rowsByPath[path] = file.Rows.ToList();
                }

                foreach (var group in file.Rows.GroupBy(row => new AccountKey(row.Iban, row.Currency)))
                {
                    if (!previews.TryGetValue((group.Key, tradeRepublicPath), out var preview))
                    {
                        preview = tradeRepublicPath is null
                            ? RabobankPreview(session, group.Key, files, knownNames)
                            : TradeRepublicPreview(session, group.Key, tradeRepublicPath, group.ToList(), ownerByIban, knownNames);
                        previews.Add((group.Key, tradeRepublicPath), preview);
                    }
                }
            }

            _paths = files.Select(file => file.Path).ToList();
            _files = files;
            _refused = refused;
            _previews = previews;
            FileNames = names;
            Accounts = previews.Values.ToList();
            LinkSharedPayments(rowsByPath);
            foreach (var preview in Accounts)
            {
                preview.PropertyChanged += (_, changed) =>
                {
                    if (changed.PropertyName == nameof(AccountPreview.OwnerIndex))
                    {
                        OnOwnerChosen(preview);
                    }
                    else if (changed.PropertyName == nameof(AccountPreview.LevelIndex))
                    {
                        OnLevelChosen(preview);
                    }
                };
                UpdateNote(preview);
            }

            AskEachLevelOnce();
            BuildReadyRows();
            Changed(nameof(FileNames));
            Changed(nameof(Accounts));
            ChangedPreviewState();
        }
        catch (Exception error)
        {
            _lastError = error;
            Error = TranslatedError();
        }
    }

    /// <summary>Imports every readable file, each all or nothing, and shows the report.</summary>
    public void Import()
    {
        Error = null;
        ClearReport();
        _lastError = null;
        _lastErrorFile = null;
        var session = _session();
        if (session is null || !CanImport)
        {
            return;
        }

        var choices = Accounts.Where(preview => preview.IsNew && preview.TradeRepublicPath is null)
            .ToDictionary(preview => preview.Account, ChoiceOf);
        var reports = new List<FileImportReport>();
        foreach (var path in _paths)
        {
            try
            {
                // A file can hold a known account and a new one: the choice is of the new one.
                var tradeRepublic = Accounts.FirstOrDefault(preview => preview.TradeRepublicPath == path && preview.IsNew);
                reports.Add(_importer.ImportFile(session, path, choices, tradeRepublic is null ? null : TradeRepublicChoiceOf(tradeRepublic)));
            }
            catch (Exception error)
            {
                // The error stays with its own file, so an earlier failed file keeps its own message.
                reports.Add(new FileImportReport { FileName = Path.GetFileName(path), Stopped = true, Error = error });
            }
        }

        // A file that could not be read stays in the report as refused, after the imported ones.
        foreach (var (path, error) in _refused)
        {
            reports.Add(new FileImportReport { FileName = Path.GetFileName(path), Stopped = true, Error = error });
        }

        _lastReports = reports;
        BuildReport(reports);
        _paths = [];
        _files = [];
        _refused = [];
        _previews = [];
        FileNames = [];
        Accounts = [];
        ReadyRows = [];
        _linked = [];
        Changed(nameof(FileNames));
        Changed(nameof(Accounts));
        Changed(nameof(ReadyRows));
        ChangedPreviewState();
    }

    /// <summary>Clears the picked files, the preview and the last report.</summary>
    public void Clear()
    {
        Error = null;
        ClearReport();
        _lastError = null;
        _lastErrorFile = null;
        _paths = [];
        _files = [];
        _refused = [];
        _previews = [];
        FileNames = [];
        Accounts = [];
        ReadyRows = [];
        _linked = [];
        Changed(nameof(FileNames));
        Changed(nameof(Accounts));
        Changed(nameof(ReadyRows));
        ChangedPreviewState();
    }

    /// <summary>Re-builds every text after a language switch.</summary>
    public void RefreshTexts()
    {
        Changed(nameof(Texts));
        foreach (var preview in Accounts)
        {
            preview.RefreshTexts();
            UpdateNote(preview);
        }

        if (_paths.Count > 0)
        {
            BuildReadyRows();
        }

        ChangedPreviewState();
        if (_lastReports is not null)
        {
            BuildReport(_lastReports);
        }

        if (_lastError is not null)
        {
            Error = TranslatedError();
        }
    }

    // Only for a new account, which has an owner once Import runs.
    private static NewAccountChoice ChoiceOf(AccountPreview preview) =>
        new(preview.Owner!.Value, preview.Level, string.IsNullOrWhiteSpace(preview.Name) ? null : preview.Name.Trim());

    // Files without shared rows go to one account per owner, so its level is the one its first file
    // asked. That file may fail, and then a later one makes the account.
    private NewAccountChoice TradeRepublicChoiceOf(AccountPreview preview) =>
        ChoiceOf(Accounts.FirstOrDefault(other => other.TradeRepublicPath is not null && other.IsNew && other.OwnerChosen && other.Owner == preview.Owner) ?? preview);

    private void AskEachLevelOnce()
    {
        var asked = new HashSet<AccountOwner>();
        foreach (var preview in Accounts.Where(preview => preview.IsNew && preview.TradeRepublicPath is not null))
        {
            preview.LevelAskedAbove = preview.Owner is { } owner && !asked.Add(owner);
        }
    }

    // An owner pick can fill the linked files of the same payment, asks the level once, and moves
    // the Import button and its reason.
    private void OnOwnerChosen(AccountPreview preview)
    {
        foreach (var group in _linked.Where(group => group.Contains(preview)))
        {
            foreach (var other in group)
            {
                if (!ReferenceEquals(other, preview) && other.OwnerIndex != preview.OwnerIndex)
                {
                    other.OwnerIndex = preview.OwnerIndex;
                }
            }

            foreach (var other in group)
            {
                UpdateNote(other);
            }
        }

        UpdateNote(preview);
        AskEachLevelOnce();
        RefreshRowLevels();
        ChangedImportState();
    }

    // A level choice changes what the import saves for a new account: at the level that saves no
    // payments the count cells show a dash, as the report will. Trade Republic files of one owner
    // share the level of the first file that asked, so every new row is read again.
    private void OnLevelChosen(AccountPreview preview)
    {
        if (!preview.IsNew)
        {
            return;
        }

        RefreshRowLevels();
    }

    private void RefreshRowLevels()
    {
        foreach (var row in ReadyRows.Where(row => row.Preview is { IsNew: true }))
        {
            row.NoPaymentsSaved = EffectiveLevel(row.Preview!) == AccountLevel.BalancesOnly;
        }

        ChangedImportState();
    }

    // The level the import uses for a new account: its own, or for a Trade Republic file the one
    // its owner's first file asked, as TradeRepublicChoiceOf reads it.
    private AccountLevel EffectiveLevel(AccountPreview preview)
    {
        if (preview.TradeRepublicPath is null)
        {
            return preview.Level;
        }

        var asker = Accounts.FirstOrDefault(other => other.IsNew && other.TradeRepublicPath is not null && other.OwnerChosen && other.Owner == preview.Owner) ?? preview;
        return asker.Level;
    }

    // Two Trade Republic files that share a payment are one person's account: the owner is asked
    // once, and a proof in one file fills the others.
    private void LinkSharedPayments(Dictionary<string, List<ImportRow>> rowsByPath)
    {
        var tradeRepublic = Accounts.Where(preview => preview.TradeRepublicPath is not null && preview.IsNew).ToList();
        var keysByPreview = tradeRepublic.ToDictionary(
            preview => preview,
            preview => rowsByPath[preview.TradeRepublicPath!].Select(row => row.TransactionId).OfType<string>().ToHashSet());
        var seen = new HashSet<AccountPreview>();
        foreach (var preview in tradeRepublic)
        {
            if (!seen.Add(preview))
            {
                continue;
            }

            var group = new HashSet<AccountPreview> { preview };
            var grew = true;
            while (grew)
            {
                grew = false;
                foreach (var other in tradeRepublic.Where(other => !group.Contains(other)))
                {
                    if (group.Any(member => keysByPreview[member].Intersect(keysByPreview[other]).Any()))
                    {
                        group.Add(other);
                        seen.Add(other);
                        grew = true;
                    }
                }
            }

            if (group.Count < 2)
            {
                continue;
            }

            _linked.Add(group);
            // A proof by IBAN goes before one by name, whichever file holds it. A member without a
            // proof for that owner takes it over, so it shows the reason.
            var proven = group.Select(member => member.Proof)
                .Where(proof => proof?.Owner is not null)
                .OrderBy(proof => proof!.Iban is null)
                .FirstOrDefault();
            if (proven?.Owner is { } owner)
            {
                foreach (var member in group)
                {
                    if (member.Proof?.Owner != owner)
                    {
                        member.Proof = proven;
                    }

                    member.ChooseOwner(owner);
                }
            }
        }
    }

    // A file that holds rows of an account asks nothing. Otherwise the owner is asked, filled in
    // with the reason when the file's content proves one.
    private AccountPreview TradeRepublicPreview(
        VaultSession session,
        AccountKey key,
        string path,
        IReadOnlyList<ImportRow> rows,
        Dictionary<string, AccountOwner> ownerByIban,
        Dictionary<string, HashSet<AccountOwner>> knownNames)
    {
        var holder = BankImporter.HolderOf(session, rows, key.Currency);
        var held = holder is not null;
        var owners = session.ListAccounts()
            .Where(account => account.Bank == Bank.TradeRepublic && account.Currency == key.Currency)
            .Select(account => account.Owner)
            .ToList();
        var preview = new AccountPreview(key, () => Texts)
        {
            IsNew = !held,
            KnownAs = holder?.DisplayName(),
            TradeRepublicPath = path,
            OwnersWithAccount = owners.ToHashSet(),
        };
        if (!held)
        {
            preview.Proof = OwnerProofs.OfRows(rows, ownerByIban, knownNames);
            if (preview.Proof.Owner is { } owner)
            {
                preview.ChooseOwner(owner);
            }
        }

        return preview;
    }

    // A new Rabobank account is proven by the names on payments to its IBAN, stored already or in
    // another file of the same pick.
    private AccountPreview RabobankPreview(
        VaultSession session,
        AccountKey key,
        List<(string Path, BankFile File)> files,
        Dictionary<string, HashSet<AccountOwner>> knownNames)
    {
        var known = session.FindAccount(key.Iban, key.Currency);
        var preview = new AccountPreview(key, () => Texts) { IsNew = known is null, KnownAs = known?.DisplayName() };
        if (preview.IsNew)
        {
            var ibanKey = Ibans.KeyOf(key.Iban);
            var stored = session.ListAccounts()
                .SelectMany(account => session.ListTransactions(account.Id))
                .Where(transaction => transaction.CounterpartyIban is { } iban && Ibans.KeyOf(iban) == ibanKey)
                .Select(transaction => transaction.CounterpartyName);
            var inPick = files.SelectMany(file => file.File.Rows)
                .Where(row => row.CounterpartyIban is { } iban && Ibans.KeyOf(iban) == ibanKey)
                .Select(row => row.CounterpartyName);
            preview.Proof = OwnerProofs.OfPaymentsTo(stored.Concat(inPick), knownNames);
            if (preview.Proof.Owner is { } owner)
            {
                preview.ChooseOwner(owner);
            }
        }

        return preview;
    }

    // The reason on the screen: why the owner is filled in, what the app found, or that the file
    // joins the chosen person's Trade Republic account. What the app cannot tell warns.
    private void UpdateNote(AccountPreview preview)
    {
        if (!preview.IsNew)
        {
            preview.Note = null;
            preview.NoteIsWarning = false;
            return;
        }

        var tradeRepublic = preview.TradeRepublicPath is not null;
        if (tradeRepublic && preview.Owner is { } chosen && preview.OwnersWithAccount.Contains(chosen))
        {
            preview.Note = string.Format(Texts.OwnerAddedToAccount, chosen.NameIn(Texts));
            preview.NoteIsWarning = false;
            return;
        }

        // The names of a Trade Republic file come from its transfers, those of a Rabobank account
        // from payments to its IBAN.
        var proof = preview.Proof;
        preview.Note = proof is null
            ? null
            : proof.Owner is { } proven
                ? preview.Owner == proven
                    ? proof.Iban is not null
                        ? string.Format(Texts.OwnerProvenByIban, DisplayText.Iban(proof.Iban), proven.NameIn(Texts))
                        : string.Format(tradeRepublic ? Texts.OwnerProvenByName : Texts.OwnerProvenByPayments, proof.Name, proven.NameIn(Texts))
                    : null
                : proof.Name is not null
                    ? string.Format(tradeRepublic ? Texts.OwnerUnknownNameFound : Texts.OwnerUnknownPaymentsName, proof.Name)
                    : null;
        preview.NoteIsWarning = preview.Note is not null && proof?.Owner is null;
    }

    // The ready table: one row per file and account. The counts and the balance check read the
    // stored data plus the file's own rows; another file of the same pick is not seen yet, so two
    // exports of one account in one pick can show more new rows than the import does.
    private void BuildReadyRows()
    {
        var rows = new List<ImportTableRow>();
        var session = _session();
        if (session is not null)
        {
            foreach (var (path, file) in _files)
            {
                var fileName = Path.GetFileName(path);
                var tradeRepublicPath = file.Bank == Bank.TradeRepublic ? path : null;
                var parts = new List<RowPart>();
                foreach (var group in file.Rows.GroupBy(row => new AccountKey(row.Iban, row.Currency)))
                {
                    parts.Add(PartOf(session, file, _previews[(group.Key, tradeRepublicPath)], group.Key, group.ToList()));
                }

                // One row with the same key and other content stops the whole file, so every row of
                // it saves nothing.
                var conflict = parts.FirstOrDefault(part => part.Conflict is not null)?.Conflict;
                foreach (var part in parts)
                {
                    rows.Add(RowOf(fileName, part, conflict));
                }
            }

            foreach (var (path, error) in _refused)
            {
                rows.Add(new ImportTableRow
                {
                    FileName = Path.GetFileName(path),
                    AccountName = Texts.NotImported,
                    AccountIsBad = true,
                    PeriodText = "-",
                    Stopped = true,
                    BalanceText = ErrorText.For(Texts, error),
                    Kind = ImportTableRow.BalanceKind.Stopped,
                });
            }
        }

        ReadyRows = rows;
        Changed(nameof(ReadyRows));
        ChangedImportState();
    }

    // What one account of one file gives, read against the stored data.
    private RowPart PartOf(VaultSession session, BankFile file, AccountPreview preview, AccountKey key, List<ImportRow> groupRows)
    {
        var period = string.Create(CultureInfo.InvariantCulture,
            $"{DateText(groupRows.Min(row => row.BookingDate))} - {DateText(groupRows.Max(row => row.BookingDate))}");
        var accountName = preview.IsNew ? string.Format(Texts.NewAccountName, preview.NewName) : preview.KnownAs!;
        if (preview.IsNew)
        {
            // A new account has no stored rows: every row is new, and the check reads the file's own rows.
            var own = groupRows.Select((row, index) => BalanceRowOf(row, index + 1)).ToList();
            var (text, kind) = file.Bank == Bank.TradeRepublic
                ? (Texts.NotInThisFile, ImportTableRow.BalanceKind.None)
                : GapText(BalanceCheck.FindGaps(own));
            return new RowPart(preview, accountName, period, groupRows.Count, 0, EffectiveLevel(preview) == AccountLevel.BalancesOnly, text, kind, null);
        }

        var account = session.FindAccount(key.Iban, key.Currency)!;
        var existing = session.ListTransactions(account.Id)
            .ToDictionary(transaction => transaction.DedupKey, transaction => transaction.ContentHash);
        // At the level that saves no payments the account holds no rows, and the check reads the
        // file's own rows, as the import does.
        var stored = file.Bank == Bank.TradeRepublic || account.Level == AccountLevel.BalancesOnly
            ? new List<BalanceRow>()
            : session.ListBalanceRows(account).ToList();
        var nextId = stored.Count == 0 ? 1 : stored.Max(row => row.Id) + 1;
        var keyed = ImportKey.Assign(groupRows, account.Level);
        var newCount = 0;
        var knownCount = 0;
        var added = new List<BalanceRow>();
        DateOnly? conflict = null;
        foreach (var item in keyed)
        {
            if (!existing.TryGetValue(item.DedupKey, out var hash))
            {
                newCount++;
                added.Add(BalanceRowOf(item.Row, nextId++));
            }
            else if (hash == item.ContentHash)
            {
                knownCount++;
            }
            else if (account.Level == AccountLevel.Everything && hash == ImportKey.ContentHashOf(item.Row, AccountLevel.AmountsAndCategories))
            {
                // Saved at the stricter level, and the wider level fills in what it saves again.
                newCount++;
            }
            else
            {
                conflict ??= item.Row.BookingDate;
            }
        }

        if (file.Bank == Bank.TradeRepublic)
        {
            return new RowPart(preview, accountName, period, newCount, knownCount, account.Level == AccountLevel.BalancesOnly, Texts.NotInThisFile, ImportTableRow.BalanceKind.None, conflict);
        }

        var (balanceText, balanceKind) = GapText(BalanceCheck.FindGaps(stored.Concat(added).ToList()));
        return new RowPart(preview, accountName, period, newCount, knownCount, account.Level == AccountLevel.BalancesOnly, balanceText, balanceKind, conflict);
    }

    private static BalanceRow BalanceRowOf(ImportRow row, long id) =>
        new(row.BookingDate, row.AmountCents, row.BalanceAfterCents, BalanceRow.SequenceOf(row.Volgnr), id);

    private (string Text, ImportTableRow.BalanceKind Kind) GapText(IReadOnlyList<DateOnly> gaps) =>
        gaps.Count == 0
            ? (Texts.AddsUpAllRows, ImportTableRow.BalanceKind.Ok)
            : (string.Format(Texts.GapOn, DateText(gaps[0])), ImportTableRow.BalanceKind.Gap);

    private ImportTableRow RowOf(string fileName, RowPart part, DateOnly? conflict)
    {
        if (conflict is { } conflictDate)
        {
            return new ImportTableRow
            {
                FileName = fileName,
                AccountName = part.AccountName,
                PeriodText = part.PeriodText,
                Stopped = true,
                BalanceText = string.Format(Texts.ConflictInFile, DateText(conflictDate)),
                Kind = ImportTableRow.BalanceKind.Stopped,
                Preview = part.Preview,
            };
        }

        return new ImportTableRow
        {
            FileName = fileName,
            AccountName = part.AccountName,
            PeriodText = part.PeriodText,
            New = part.New,
            Known = part.Known,
            NoPaymentsSaved = part.NoPaymentsSaved,
            BalanceText = part.BalanceText,
            Kind = part.Kind,
            Preview = part.Preview,
        };
    }

    // The report: the same table as the ready one, now with the owner, the dates the data covers,
    // and "To look at" with one entry per gap, missing IBAN or refused file.
    private void BuildReport(IReadOnlyList<FileImportReport> reports)
    {
        var rows = new List<ImportTableRow>();
        var entries = new List<LookAtEntry>();
        var totalNew = 0;
        var sumsAllRows = false;
        foreach (var report in reports)
        {
            if (report.Stopped)
            {
                var detail = report.ConflictDate is { } conflictDate
                    ? string.Format(Texts.ImportStopped, DateText(conflictDate))
                    : report.Error is { } error ? ErrorText.For(Texts, error) : Texts.NotImported;
                rows.Add(new ImportTableRow
                {
                    FileName = report.FileName,
                    AccountName = Texts.NotImported,
                    AccountIsBad = true,
                    PeriodText = "-",
                    Stopped = true,
                    BalanceText = detail,
                    Kind = ImportTableRow.BalanceKind.Stopped,
                });
                entries.Add(new LookAtEntry
                {
                    Title = string.Format(report.ConflictDate is null ? Texts.FileNotReadTitle : Texts.FileNotImportedTitle, report.FileName),
                    Detail = detail,
                });
                continue;
            }

            foreach (var account in report.Accounts)
            {
                totalNew += account.Imported;
                sumsAllRows |= account.SumsAllRows;
                var (balanceText, balanceKind) = account.SumsAllRows
                    ? (Texts.NotInThisFile, ImportTableRow.BalanceKind.None)
                    : GapText(account.BalanceGaps);
                rows.Add(new ImportTableRow
                {
                    FileName = report.FileName,
                    AccountName = account.Name,
                    OwnerName = account.Owner.NameIn(Texts),
                    PeriodText = string.Create(CultureInfo.InvariantCulture, $"{DateText(account.PeriodFrom)} - {DateText(account.PeriodTo)}"),
                    New = account.Imported,
                    Known = account.AlreadyThere,
                    NoPaymentsSaved = account.NoPaymentsSaved,
                    BalanceText = balanceText,
                    Kind = balanceKind,
                });
                foreach (var gap in account.BalanceGaps)
                {
                    entries.Add(new LookAtEntry
                    {
                        Title = string.Format(Texts.GapEntryTitle, account.Name, DateText(gap)),
                        Detail = Texts.GapEntryDetail,
                    });
                }

                if (account.AsksTransferIban)
                {
                    var id = _session()?.FindAccount(account.Account.Iban, account.Account.Currency)?.Id;
                    entries.Add(new LookAtEntry
                    {
                        Title = string.Format(Texts.NoIbanEntryTitle, account.Name),
                        Detail = Texts.NoIbanEntryDetail,
                        ActionText = id is null ? null : Texts.FillInIban,
                        AccountId = id,
                    });
                }
            }
        }

        if (sumsAllRows)
        {
            entries.Add(new LookAtEntry { Title = Texts.NoBalanceEntryTitle, Detail = Texts.NoBalanceEntryDetail });
        }

        ReportRows = rows;
        LookAtEntries = entries;
        ReportTitle = string.Format(Texts.ImportedCount, totalNew.ToString("N0", CultureInfo.CurrentCulture));
        HasImportedCheck = totalNew > 0;
        ReportDate = _clock.GetLocalNow().ToString("d MMMM yyyy, HH:mm", CultureInfo.CurrentCulture);
        _dataCovers = DataCoversText();
        Changed(nameof(ReportRows));
        Changed(nameof(LookAtEntries));
        Changed(nameof(ReportTitle));
        Changed(nameof(HasImportedCheck));
        Changed(nameof(ReportDate));
        Changed(nameof(DataCovers));
        Changed(nameof(HasDataCovers));
        Changed(nameof(HasLookAt));
        Changed(nameof(HasReport));
    }

    // The dates the data now covers: the earliest first and the latest last date over all accounts.
    private string? DataCoversText()
    {
        var session = _session();
        if (session is null)
        {
            return null;
        }

        DateOnly? from = null;
        DateOnly? upTo = null;
        foreach (var account in session.ListAccounts())
        {
            var (accountFrom, accountUpTo) = session.FindDates(account.Id);
            if (accountFrom is not null && (from is null || accountFrom < from))
            {
                from = accountFrom;
            }

            if (accountUpTo is not null && (upTo is null || accountUpTo > upTo))
            {
                upTo = accountUpTo;
            }
        }

        if (from is null || upTo is null)
        {
            return null;
        }

        return string.Format(Texts.DataNowRuns, DateText(from.Value), DateText(upTo.Value));
    }

    private void ClearReport()
    {
        _lastReports = null;
        _dataCovers = null;
        ReportRows = [];
        LookAtEntries = [];
        ReportTitle = "";
        ReportDate = "";
        HasImportedCheck = false;
        Changed(nameof(ReportRows));
        Changed(nameof(LookAtEntries));
        Changed(nameof(ReportTitle));
        Changed(nameof(ReportDate));
        Changed(nameof(HasImportedCheck));
        Changed(nameof(DataCovers));
        Changed(nameof(HasDataCovers));
        Changed(nameof(HasLookAt));
        Changed(nameof(HasReport));
    }

    private void ChangedPreviewState()
    {
        Changed(nameof(HasPreview));
        Changed(nameof(ReadyTitle));
        Changed(nameof(NewAccounts));
        Changed(nameof(NewAccountsTitle));
        ChangedImportState();
    }

    private void ChangedImportState()
    {
        Changed(nameof(CanImport));
        Changed(nameof(ImportButtonText));
        Changed(nameof(ImportHint));
        Changed(nameof(HasImportHint));
    }

    // The error in the current language, with the file name in front when a file caused it.
    private string TranslatedError() => _lastErrorFile is null
        ? ErrorText.For(Texts, _lastError!)
        : string.Create(CultureInfo.InvariantCulture, $"{_lastErrorFile}: {ErrorText.For(Texts, _lastError!)}");

    private string DateText(DateOnly date) => DisplayText.Date(date, DateOnly.FromDateTime(_clock.GetLocalNow().DateTime));

    private void Changed(string property) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));

    // One account of one file, as the ready table reads it before the row is built.
    private sealed record RowPart(
        AccountPreview Preview,
        string AccountName,
        string PeriodText,
        int New,
        int Known,
        bool NoPaymentsSaved,
        string BalanceText,
        ImportTableRow.BalanceKind Kind,
        DateOnly? Conflict);
}

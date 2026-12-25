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
    private List<(string Path, BankFile File)> _files = [];
    private List<(string Path, Exception Error)> _refused = [];
    private Dictionary<(AccountKey Account, string? TradeRepublicPath), AccountPreview> _previews = [];
    private string? _error;
    private Exception? _lastError;
    private string? _lastErrorFile;
    private List<FileImportReport>? _lastReports;
    private string? _dataCovers;
    private DateTimeOffset? _reportTime;
    // Set when a known account at Amounts and categories holds rows of the pick whose type does not
    // settle the category: importing the file again recomputes their saved category, so Import stays on.
    private bool _recategorizes;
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

    public IReadOnlyList<AccountPreview> Accounts { get; private set; } = [];

    /// <summary>The ready table: one row per file and account, with what the import will do.</summary>
    public IReadOnlyList<ImportTableRow> ReadyRows { get; private set; } = [];

    /// <summary>The files the app cannot read: the red line under the ready table, with the text behind its (i).</summary>
    public IReadOnlyList<RefusedLine> RefusedLines { get; private set; } = [];

    public bool HasPreview => _files.Count > 0;

    public string ReadyTitle => string.Format(Texts.ReadyToImport, _files.Count);

    /// <summary>The previews of the accounts that are new, each with its own block.</summary>
    public IReadOnlyList<AccountPreview> NewAccounts => Accounts.Where(preview => preview.IsNew).ToList();

    public string NewAccountsTitle => string.Format(Texts.NewAccountsTitle, NewAccounts.Count);

    /// <summary>How many transactions the import would add, over the rows that save payments.</summary>
    public int TotalNew => ReadyRows.Where(row => !row.Stopped && !row.NoPaymentsSaved).Sum(row => row.New);

    private bool HasBalanceOnlyRows => ReadyRows.Any(row => !row.Stopped && row.NoPaymentsSaved);

    // A refused file stops too, but it saves nothing either way; only a conflict row is a reason
    // to keep Import on.
    private bool HasConflictRows => ReadyRows.Any(row => row.Stopped && row.Preview is not null);

    public string ImportButtonText => TotalNew > 0
        ? string.Format(Texts.ImportCount, TotalNew.ToString("N0", CultureInfo.CurrentCulture))
        : Texts.ImportButton;

    /// <summary>Import runs only when every new account has an owner and there is something to do.</summary>
    public bool CanImport => HasPreview
        && Accounts.All(preview => !preview.IsNew || preview.OwnerChosen)
        && (TotalNew > 0 || HasBalanceOnlyRows || HasConflictRows || _recategorizes);

    /// <summary>Why Import waits, or that there is nothing new, next to the button.</summary>
    public string? ImportHint
    {
        get
        {
            if (!HasPreview)
            {
                return null;
            }

            var waiting = Accounts.FirstOrDefault(preview => preview.IsNew && !preview.OwnerChosen);
            if (waiting is not null)
            {
                return string.Format(Texts.ChooseOwnerFirst, waiting.PreviewName);
            }

            return TotalNew > 0 || HasBalanceOnlyRows || HasConflictRows ? null : Texts.NothingNewToImport;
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
            Changed(nameof(ErrorMore));
            Changed(nameof(ErrorAbout));
        }
    }

    public bool HasError => Error is not null;

    /// <summary>The text behind the (i) of the error line, when the error names missing columns.</summary>
    public string? ErrorMore => _lastError is KnownErrorException { Kind: ErrorKind.MissingColumns, Items: { Count: > 0 } items }
        ? string.Format(Texts.MissingColumnsMore, string.Join(", ", items))
        : null;

    /// <summary>What the (i) of the error line is about: the file that caused it.</summary>
    public string? ErrorAbout => ErrorMore is null ? null : _lastErrorFile;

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
        // A refused pick replaces the earlier one: clear it first, so a failure cannot leave the
        // earlier files active.
        ClearPick();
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
            var rowsByPath = new Dictionary<string, List<ImportRow>>();
            foreach (var (path, file) in files)
            {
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

            _files = files;
            _refused = refused;
            _previews = previews;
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
            Changed(nameof(Accounts));
            ChangedPreviewState();
        }
        catch (Exception error)
        {
            _lastError = error;
            Error = TranslatedError();
        }
    }

    /// <summary>A drop that holds no local file says so, where a cancelled pick says nothing.</summary>
    public void DropWithoutFiles()
    {
        _lastError = null;
        _lastErrorFile = null;
        Error = Texts.NoFilesDropped;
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
        foreach (var (path, _) in _files)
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
            reports.Add(new FileImportReport { FileName = Path.GetFileName(path), Stopped = true, Error = error, Refused = true });
        }

        _lastReports = reports;
        _reportTime = _clock.GetLocalNow();
        BuildReport(reports);
        ClearPick();
    }

    /// <summary>Clears the picked files, the preview and the last report.</summary>
    public void Clear()
    {
        Error = null;
        ClearReport();
        _lastError = null;
        _lastErrorFile = null;
        ClearPick();
    }

    // Empties the pick: the files, their previews and the ready table.
    private void ClearPick()
    {
        _files = [];
        _refused = [];
        _previews = [];
        Accounts = [];
        ReadyRows = [];
        RefusedLines = [];
        _linked = [];
        _recategorizes = false;
        Changed(nameof(Accounts));
        Changed(nameof(ReadyRows));
        Changed(nameof(RefusedLines));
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

        if (HasPreview)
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
        // The owner can move a Trade Republic file to another account, so every row is read again.
        BuildReadyRows();
    }

    // A level choice changes what the import saves for a new account: at the level that saves no
    // payments the count cells show a dash, as the report will. Trade Republic files of one owner
    // share the level of the first file that asked, so every row is read again.
    private void OnLevelChosen(AccountPreview preview)
    {
        if (!preview.IsNew)
        {
            return;
        }

        BuildReadyRows();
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
            KnownAccount = holder,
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
        var preview = new AccountPreview(key, () => Texts) { IsNew = known is null, KnownAccount = known };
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
    // stored data, what the earlier files of the same pick add and the file's own earlier adds, so
    // they equal what the import does over the whole pick.
    private void BuildReadyRows()
    {
        var rows = new List<ImportTableRow>();
        var session = _session();
        _recategorizes = false;
        if (session is not null)
        {
            // Per target account: the stored rows and balances, plus what the earlier files add.
            var states = new Dictionary<object, AccountState>();
            foreach (var (path, file) in _files)
            {
                var fileName = Path.GetFileName(path);
                var tradeRepublicPath = file.Bank == Bank.TradeRepublic ? path : null;
                var parts = new List<RowPart>();
                foreach (var group in file.Rows.GroupBy(row => new AccountKey(row.Iban, row.Currency)))
                {
                    parts.Add(PartOf(session, file, _previews[(group.Key, tradeRepublicPath)], group.Key, group.ToList(), states));
                }

                // One row with the same key and other content stops the whole file, so every row of
                // it saves nothing and the file adds nothing to the counts of the next one.
                var conflict = parts.FirstOrDefault(part => part.Conflict is not null)?.Conflict;
                if (conflict is null)
                {
                    foreach (var part in parts)
                    {
                        part.Commit();
                        _recategorizes |= part.Recategorizes;
                        SetBalanceText(part);
                    }
                }

                foreach (var part in parts)
                {
                    rows.Add(RowOf(fileName, part, conflict));
                }
            }

            foreach (var (path, error) in _refused)
            {
                rows.Add(new ImportTableRow(() => Texts)
                {
                    FileName = Path.GetFileName(path),
                    AccountName = Texts.NotImported,
                    AccountIsBad = true,
                    PeriodText = "-",
                    Stopped = true,
                    BalanceText = "-",
                    Kind = ImportTableRow.BalanceKind.None,
                });
            }
        }

        ReadyRows = rows;
        RefusedLines = _refused.Select(item => RefusedLineOf(item.Path, item.Error)).ToList();
        Changed(nameof(ReadyRows));
        Changed(nameof(RefusedLines));
        ChangedImportState();
    }

    // What one account of one file gives, read against the stored data, the earlier files of the
    // pick and this file's own earlier adds. The additions stay out of the account's state until
    // the whole file is known to stop nowhere, because a stopped file saves nothing.
    private RowPart PartOf(VaultSession session, BankFile file, AccountPreview preview, AccountKey key, List<ImportRow> groupRows, Dictionary<object, AccountState> states)
    {
        var period = string.Create(CultureInfo.InvariantCulture,
            $"{DateText(groupRows.Min(row => row.BookingDate))} - {DateText(groupRows.Max(row => row.BookingDate))}");
        var target = TargetOf(session, preview, key);
        var state = StateOf(session, states, preview, key, target, file.Bank);
        var part = new RowPart
        {
            Preview = preview,
            AccountName = target is null ? string.Format(Texts.NewAccountName, preview.NewName) : target.DisplayName(),
            PeriodText = period,
            State = state,
            NoPaymentsSaved = !state.SavesPayments,
        };
        var keyed = ImportKey.Assign(groupRows, state.Level);
        // The import reads its own earlier adds inside the file's transaction, so a second row with
        // a key this file already added matches against that add, not against the stored rows.
        var ownHashes = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var item in keyed)
        {
            ownHashes.TryGetValue(item.DedupKey, out var ownHash);
            state.Hashes.TryGetValue(item.DedupKey, out var storedHash);
            var match = BankImporter.Match(ownHash ?? storedHash, item, state.Level);
            if (match == BankImporter.RowMatch.New)
            {
                part.New++;
                if (state.SavesPayments)
                {
                    part.AddedHashes.Add(new KeyValuePair<string, string>(item.DedupKey, item.ContentHash));
                    ownHashes[item.DedupKey] = item.ContentHash;
                    part.AddedBalances.Add(BankImporter.BalanceRowOf(item.Row, state.NextId++));
                }
            }
            else if (match == BankImporter.RowMatch.FillIn)
            {
                // The wider level fills in what it saves again; the dates and amounts stay.
                part.New++;
                if (state.SavesPayments)
                {
                    part.AddedHashes.Add(new KeyValuePair<string, string>(item.DedupKey, item.ContentHash));
                    ownHashes[item.DedupKey] = item.ContentHash;
                }
            }
            else if (match == BankImporter.RowMatch.Known)
            {
                part.Known++;
                // At the level that hides the texts the import computes the saved category again,
                // unless the row's type settles it.
                part.Recategorizes |= BankImporter.RecomputesSavedCategory(state.Level, item.Row);
            }
            else
            {
                part.Conflict ??= item.Row.BookingDate;
            }
        }

        if (!state.SavesPayments)
        {
            // The level that saves no payments leaves no stored rows, so the check reads this
            // file's own rows, as the import does.
            part.OwnBalances.AddRange(keyed.Select((item, index) => BankImporter.BalanceRowOf(item.Row, index)));
        }

        return part;
    }

    // The account a preview's rows belong to: the one that holds them, or the chosen owner's own
    // Trade Republic account when the file joins it. Null while the account is new.
    private static Account? TargetOf(VaultSession session, AccountPreview preview, AccountKey key)
    {
        if (preview.KnownAccount is { } known)
        {
            return known;
        }

        if (preview.TradeRepublicPath is not null && preview.Owner is { } owner && preview.OwnersWithAccount.Contains(owner))
        {
            return BankImporter.FindOwnAccount(session, key.Currency, owner);
        }

        return null;
    }

    // The state of the account a preview's rows belong to, loaded once per pick.
    private AccountState StateOf(VaultSession session, Dictionary<object, AccountState> states, AccountPreview preview, AccountKey key, Account? target, Bank bank)
    {
        var stateKey = StateKeyOf(preview, key, target);
        if (states.TryGetValue(stateKey, out var state))
        {
            return state;
        }

        var level = target?.Level ?? EffectiveLevel(preview);
        var balances = target is null || bank == Bank.TradeRepublic || level == AccountLevel.BalancesOnly
            ? new List<BalanceRow>()
            : session.ListBalanceRows(target).ToList();
        state = new AccountState
        {
            Hashes = target is null
                ? new Dictionary<string, string>()
                : session.ListTransactions(target.Id).ToDictionary(transaction => transaction.DedupKey, transaction => transaction.ContentHash),
            Balances = balances,
            Level = level,
            SumsAllRows = bank == Bank.TradeRepublic,
            SavesPayments = level != AccountLevel.BalancesOnly,
            NextId = balances.Count == 0 ? 1 : balances.Max(row => row.Id) + 1,
        };
        states.Add(stateKey, state);
        return state;
    }

    // The key of the account a preview's rows belong to: the account itself when there is one, else
    // the new account the import would make. A Rabobank file finds its account by IBAN, a Trade
    // Republic file by its holder or its owner, so two files that land on one account share its state.
    private static object StateKeyOf(AccountPreview preview, AccountKey key, Account? target)
    {
        if (target is not null)
        {
            return target.Id;
        }

        if (preview.TradeRepublicPath is null)
        {
            return key;
        }

        return (key, preview.Owner);
    }

    // The balance check of one row, read after the file's additions are in: over everything the
    // account holds then, or over the file's own rows at the level that saves no payments.
    private void SetBalanceText(RowPart part)
    {
        if (part.State.SumsAllRows)
        {
            part.BalanceText = Texts.NotInThisFile;
            part.Kind = ImportTableRow.BalanceKind.None;
            return;
        }

        var (text, kind) = GapText(BalanceCheck.FindGaps(part.State.SavesPayments ? part.State.Balances : part.OwnBalances));
        part.BalanceText = text;
        part.Kind = kind;
    }

    private (string Text, ImportTableRow.BalanceKind Kind) GapText(IReadOnlyList<DateOnly> gaps) =>
        gaps.Count == 0
            ? (Texts.AddsUpAllRows, ImportTableRow.BalanceKind.Ok)
            : (string.Format(Texts.GapOn, DateText(gaps[0])), ImportTableRow.BalanceKind.Gap);

    private ImportTableRow RowOf(string fileName, RowPart part, DateOnly? conflict)
    {
        if (conflict is { } conflictDate)
        {
            return new ImportTableRow(() => Texts)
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

        return new ImportTableRow(() => Texts)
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
        // The gaps and the missing IBAN are read once per account, from its last report: the import
        // checks the whole account after each file, so an earlier file's gap may be closed already.
        var lastByAccount = new Dictionary<AccountKey, AccountImportReport>();
        foreach (var report in reports)
        {
            if (!report.Stopped)
            {
                foreach (var account in report.Accounts)
                {
                    lastByAccount[account.Account] = account;
                }
            }
        }

        foreach (var report in reports)
        {
            if (report.Stopped)
            {
                if (report.Refused && report.Error is { } refusedError)
                {
                    // A file the app cannot read: "-" in the table, and the reason once, here in "To look at".
                    var (reason, more) = RefusedReason(refusedError);
                    rows.Add(new ImportTableRow(() => Texts)
                    {
                        FileName = report.FileName,
                        AccountName = Texts.NotImported,
                        AccountIsBad = true,
                        Stopped = true,
                        BalanceText = "-",
                        Kind = ImportTableRow.BalanceKind.None,
                    });
                    entries.Add(new LookAtEntry(() => Texts)
                    {
                        Title = string.Format(Texts.FileNotReadTitle, report.FileName),
                        Detail = reason,
                        More = more,
                        MoreAbout = report.FileName,
                    });
                    continue;
                }

                var detail = report.ConflictDate is { } conflictDate
                    ? string.Format(Texts.ImportStopped, DateText(conflictDate))
                    : report.Error is { } error ? ErrorText.For(Texts, error) : Texts.NotImported;
                rows.Add(new ImportTableRow(() => Texts)
                {
                    FileName = report.FileName,
                    AccountName = Texts.NotImported,
                    AccountIsBad = true,
                    Stopped = true,
                    BalanceText = detail,
                    Kind = ImportTableRow.BalanceKind.Stopped,
                });
                entries.Add(new LookAtEntry(() => Texts)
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
                rows.Add(new ImportTableRow(() => Texts)
                {
                    FileName = report.FileName,
                    AccountName = account.Name,
                    OwnerName = account.Owner.NameIn(Texts),
                    New = account.Imported,
                    Known = account.AlreadyThere,
                    NoPaymentsSaved = account.NoPaymentsSaved,
                    BalanceText = balanceText,
                    Kind = balanceKind,
                });
                if (!ReferenceEquals(lastByAccount[account.Account], account))
                {
                    continue;
                }

                foreach (var gap in account.BalanceGaps)
                {
                    entries.Add(new LookAtEntry(() => Texts)
                    {
                        Title = string.Format(Texts.GapEntryTitle, account.Name, DateText(gap)),
                        Detail = Texts.GapEntryDetail,
                    });
                }

                if (account.AsksTransferIban)
                {
                    var id = _session()?.FindAccount(account.Account.Iban, account.Account.Currency)?.Id;
                    entries.Add(new LookAtEntry(() => Texts)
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
            entries.Add(new LookAtEntry(() => Texts) { Title = Texts.NoBalanceEntryTitle, Detail = Texts.NoBalanceEntryDetail });
        }

        ReportRows = rows;
        LookAtEntries = entries;
        ReportTitle = string.Format(Texts.ImportedCount, totalNew.ToString("N0", CultureInfo.CurrentCulture));
        HasImportedCheck = totalNew > 0;
        ReportDate = _reportTime?.ToString("d MMMM yyyy, HH:mm", CultureInfo.CurrentCulture) ?? "";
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
        _reportTime = null;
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

    // The red line of a file the app cannot read: how many columns are missing, and behind the (i) their names.
    private RefusedLine RefusedLineOf(string path, Exception error)
    {
        var fileName = Path.GetFileName(path);
        var (reason, more) = RefusedReason(error);
        return new RefusedLine(() => Texts, fileName, $"{fileName}: {reason}", more);
    }

    // The reason of a file the app cannot read, short, and the text behind its (i) when it has one.
    private (string Reason, string? More) RefusedReason(Exception error) =>
        error is KnownErrorException { Kind: ErrorKind.MissingColumns, Items: { Count: > 0 } items }
            ? (string.Format(Texts.MissingColumns, items.Count), string.Format(Texts.MissingColumnsMore, string.Join(", ", items)))
            : (ErrorText.For(Texts, error), null);

    // The error in the current language, with the file name in front when a file caused it.
    private string TranslatedError() => _lastErrorFile is null
        ? ErrorText.For(Texts, _lastError!)
        : string.Create(CultureInfo.InvariantCulture, $"{_lastErrorFile}: {ErrorText.For(Texts, _lastError!)}");

    private string DateText(DateOnly date) => DisplayText.Date(date, DateOnly.FromDateTime(_clock.GetLocalNow().DateTime));

    private void Changed(string property) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));

    // The stored rows of one target account, plus what the earlier files of this pick add to them.
    private sealed class AccountState
    {
        public required Dictionary<string, string> Hashes { get; init; }

        public required List<BalanceRow> Balances { get; init; }

        public required AccountLevel Level { get; init; }

        /// <summary>Trade Republic gives no balance: the check reads the sum of all rows.</summary>
        public required bool SumsAllRows { get; init; }

        /// <summary>Whether the level saves payments; below it only month balances are saved.</summary>
        public required bool SavesPayments { get; init; }

        public long NextId { get; set; }
    }

    // One account of one file, as the ready table reads it before the row is built. Commit adds what
    // the file saves to the account's state; it runs only when no row of the file conflicts, because
    // a stopped file saves nothing.
    private sealed class RowPart
    {
        public required AccountPreview Preview { get; init; }

        public required string AccountName { get; init; }

        public required string PeriodText { get; init; }

        public required AccountState State { get; init; }

        public int New { get; set; }

        public int Known { get; set; }

        public bool NoPaymentsSaved { get; set; }

        public bool Recategorizes { get; set; }

        public DateOnly? Conflict { get; set; }

        public string BalanceText { get; set; } = "";

        public ImportTableRow.BalanceKind Kind { get; set; }

        public List<KeyValuePair<string, string>> AddedHashes { get; } = [];

        public List<BalanceRow> AddedBalances { get; } = [];

        /// <summary>This file's rows as balance rows, for the check at the level that saves no payments.</summary>
        public List<BalanceRow> OwnBalances { get; } = [];

        public void Commit()
        {
            foreach (var added in AddedHashes)
            {
                State.Hashes[added.Key] = added.Value;
            }

            State.Balances.AddRange(AddedBalances);
        }
    }
}

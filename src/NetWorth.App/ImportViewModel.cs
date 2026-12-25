using System.ComponentModel;
using System.Globalization;
using NetWorth.DAL;
using NetWorth.Lib;

namespace NetWorth.App;

/// <summary>
/// The Import screen: pick one or more bank CSV files, see what they hold per account, choose
/// the owner and the level for accounts that are new, and import. The app works out whose file it
/// is from its content and says why; without proof nothing is filled in and Import waits until
/// every new account has an owner. The report says what each file gave and where the balance does
/// not add up.
/// </summary>
public sealed class ImportViewModel : INotifyPropertyChanged
{
    private readonly Func<VaultSession?> _session;
    private readonly Func<Texts> _texts;
    private readonly BankImporter _importer = new();
    private readonly TimeProvider _clock;
    private IReadOnlyList<string> _paths = [];
    private string? _error;
    private Exception? _lastError;
    private string? _lastErrorFile;
    private string? _report;
    private List<FileImportReport>? _lastReports;
    // Trade Republic previews that share a payment ask the owner once; the groups hold them.
    private List<HashSet<AccountPreview>> _linked = [];

    public ImportViewModel(Func<VaultSession?> session, Func<Texts> texts, TimeProvider? clock = null)
    {
        _session = session;
        _texts = texts;
        _clock = clock ?? TimeProvider.System;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public Texts Texts => _texts();

    public IReadOnlyList<string> FileNames { get; private set; } = [];

    public IReadOnlyList<AccountPreview> Accounts { get; private set; } = [];

    /// <summary>Import runs only when every new account has an owner; never a silent Me.</summary>
    public bool CanImport => _paths.Count > 0 && Accounts.All(preview => !preview.IsNew || preview.OwnerChosen);

    /// <summary>Why Import waits, naming the file or account that still needs an owner.</summary>
    public string? ImportHint
    {
        get
        {
            if (_paths.Count == 0 || CanImport)
            {
                return null;
            }

            var waiting = Accounts.First(preview => preview.IsNew && !preview.OwnerChosen);
            return string.Format(Texts.ChooseOwnerFirst, waiting.PreviewName);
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

    public string? Report
    {
        get => _report;
        private set
        {
            _report = value;
            Changed(nameof(Report));
            Changed(nameof(HasReport));
        }
    }

    public bool HasReport => Report is not null;

    /// <summary>Reads the picked files and builds the preview. A refused file shows its error.</summary>
    public void UseFiles(IReadOnlyList<string> paths)
    {
        Error = null;
        Report = null;
        _lastError = null;
        _lastErrorFile = null;
        _lastReports = null;
        _linked = [];
        // A refused pick replaces the earlier one: clear it first, so a failure cannot leave the
        // earlier files active.
        _paths = [];
        FileNames = [];
        Accounts = [];
        Changed(nameof(FileNames));
        Changed(nameof(Accounts));
        ChangedImportState();
        var session = _session();
        if (session is null || paths.Count == 0)
        {
            return;
        }

        try
        {
            // Read every file first, so a proof can see the whole pick.
            var files = new List<(string Path, BankFile File)>();
            foreach (var path in paths)
            {
                BankFile file;
                try
                {
                    file = _importer.Read(path);
                }
                catch (Exception error)
                {
                    // The whole pick is refused, and the error names the file that caused it.
                    _lastError = error;
                    _lastErrorFile = Path.GetFileName(path);
                    Error = TranslatedError();
                    return;
                }

                files.Add((path, file));
            }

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

                    preview.Rows += group.Count();
                }
            }

            _paths = paths;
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
                };
                UpdateNote(preview);
            }

            AskEachLevelOnce();
            Changed(nameof(FileNames));
            Changed(nameof(Accounts));
            ChangedImportState();
        }
        catch (Exception error)
        {
            _lastError = error;
            Error = TranslatedError();
        }
    }

    /// <summary>Imports every picked file, each all or nothing, and shows the report.</summary>
    public void Import()
    {
        Error = null;
        Report = null;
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

        _lastReports = reports;
        Report = ReportText(reports);
        _paths = [];
        FileNames = [];
        Accounts = [];
        _linked = [];
        Changed(nameof(FileNames));
        Changed(nameof(Accounts));
        ChangedImportState();
    }

    /// <summary>Clears the picked files, the preview and the last report.</summary>
    public void Clear()
    {
        Error = null;
        Report = null;
        _lastError = null;
        _lastErrorFile = null;
        _lastReports = null;
        _paths = [];
        FileNames = [];
        Accounts = [];
        _linked = [];
        Changed(nameof(FileNames));
        Changed(nameof(Accounts));
        ChangedImportState();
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

        ChangedImportState();
        if (_lastReports is not null)
        {
            Report = ReportText(_lastReports);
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
        ChangedImportState();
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
    // joins the chosen person's Trade Republic account.
    private void UpdateNote(AccountPreview preview)
    {
        if (!preview.IsNew)
        {
            preview.Note = null;
            return;
        }

        var tradeRepublic = preview.TradeRepublicPath is not null;
        if (tradeRepublic && preview.Owner is { } chosen && preview.OwnersWithAccount.Contains(chosen))
        {
            preview.Note = string.Format(Texts.OwnerAddedToAccount, chosen.NameIn(Texts));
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
    }

    private void ChangedImportState()
    {
        Changed(nameof(CanImport));
        Changed(nameof(ImportHint));
        Changed(nameof(HasImportHint));
    }

    // The error in the current language, with the file name in front when a file caused it.
    private string TranslatedError() => _lastErrorFile is null
        ? ErrorText.For(Texts, _lastError!)
        : string.Create(CultureInfo.InvariantCulture, $"{_lastErrorFile}: {ErrorText.For(Texts, _lastError!)}");

    private string ReportText(IReadOnlyList<FileImportReport> reports)
    {
        var lines = new List<string>();
        foreach (var report in reports)
        {
            if (report.Stopped)
            {
                lines.Add(report.ConflictDate is { } date
                    ? string.Create(CultureInfo.InvariantCulture, $"{report.FileName}: {string.Format(Texts.ImportStopped, DateText(date))}")
                    : report.Error is { } error
                        ? string.Create(CultureInfo.InvariantCulture, $"{report.FileName}: {ErrorText.For(Texts, error)}")
                        : string.Create(CultureInfo.InvariantCulture, $"{report.FileName}: {Texts.ImportFailed}"));
                continue;
            }

            lines.Add(report.FileName);
            foreach (var account in report.Accounts)
            {
                var named = string.Create(CultureInfo.InvariantCulture, $"{account.Name} ({account.Owner.NameIn(Texts)})");
                lines.Add(account.NoPaymentsSaved
                    ? string.Create(CultureInfo.InvariantCulture, $"{named}: {Texts.NoPaymentsSaved}")
                    : string.Create(CultureInfo.InvariantCulture, $"{named}: {string.Format(Texts.ImportedReport, account.Imported, account.AlreadyThere)}"));
                foreach (var gap in account.BalanceGaps)
                {
                    lines.Add(string.Format(Texts.BalanceGap, DateText(gap)));
                }

                if (account.SumsAllRows)
                {
                    lines.Add(Texts.TradeRepublicBalanceNote);
                }

                if (account.AsksTransferIban)
                {
                    lines.Add(Texts.TradeRepublicIbanNote);
                }
            }
        }

        return string.Join("\n", lines);
    }

    private string DateText(DateOnly date) => DisplayText.Date(date, DateOnly.FromDateTime(_clock.GetLocalNow().DateTime));

    private void Changed(string property) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
}

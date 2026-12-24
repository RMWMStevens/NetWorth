using System.ComponentModel;
using System.Globalization;
using NetWorth.DAL;
using NetWorth.Lib;

namespace NetWorth.App;

/// <summary>
/// The Import screen: pick one or more bank CSV files, see what they hold per account, choose
/// the owner and the level for accounts that are new, and import. The report says what each file
/// gave and where the balance does not add up.
/// </summary>
public sealed class ImportViewModel : INotifyPropertyChanged
{
    private readonly Func<VaultSession?> _session;
    private readonly Func<Texts> _texts;
    private readonly BankImporter _importer = new();
    private IReadOnlyList<string> _paths = [];
    private string? _error;
    private Exception? _lastError;
    private string? _lastErrorFile;
    private string? _report;
    private List<FileImportReport>? _lastReports;

    public ImportViewModel(Func<VaultSession?> session, Func<Texts> texts)
    {
        _session = session;
        _texts = texts;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public Texts Texts => _texts();

    public IReadOnlyList<string> FileNames { get; private set; } = [];

    public IReadOnlyList<AccountPreview> Accounts { get; private set; } = [];

    public bool CanImport => _paths.Count > 0;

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
        // A refused pick replaces the earlier one: clear it first, so a failure cannot leave the
        // earlier files active.
        _paths = [];
        FileNames = [];
        Accounts = [];
        Changed(nameof(FileNames));
        Changed(nameof(Accounts));
        Changed(nameof(CanImport));
        var session = _session();
        if (session is null || paths.Count == 0)
        {
            return;
        }

        try
        {
            var previews = new Dictionary<(AccountKey Account, string? TradeRepublicPath), AccountPreview>();
            var names = new List<string>();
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

                names.Add(Path.GetFileName(path));
                var tradeRepublicPath = file.Bank == Bank.TradeRepublic ? path : null;
                foreach (var group in file.Rows.GroupBy(row => new AccountKey(row.Iban, row.Currency)))
                {
                    if (!previews.TryGetValue((group.Key, tradeRepublicPath), out var preview))
                    {
                        preview = tradeRepublicPath is null
                            ? new AccountPreview(group.Key, () => Texts) { IsNew = session.FindAccount(group.Key.Iban, group.Key.Currency) is null }
                            : TradeRepublicPreview(session, group.Key, tradeRepublicPath, group.ToList());
                        previews.Add((group.Key, tradeRepublicPath), preview);
                    }

                    preview.Rows += group.Count();
                }
            }

            _paths = paths;
            FileNames = names;
            Accounts = previews.Values.ToList();
            foreach (var preview in Accounts)
            {
                preview.PropertyChanged += (_, changed) =>
                {
                    if (changed.PropertyName == nameof(AccountPreview.OwnerIndex))
                    {
                        AskEachLevelOnce();
                    }
                };
            }

            AskEachLevelOnce();
            Changed(nameof(FileNames));
            Changed(nameof(Accounts));
            Changed(nameof(CanImport));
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
        if (session is null || _paths.Count == 0)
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
                var tradeRepublic = Accounts.FirstOrDefault(preview => preview.TradeRepublicPath == path);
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
        Changed(nameof(FileNames));
        Changed(nameof(Accounts));
        Changed(nameof(CanImport));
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
        Changed(nameof(FileNames));
        Changed(nameof(Accounts));
        Changed(nameof(CanImport));
    }

    /// <summary>Re-builds every text after a language switch.</summary>
    public void RefreshTexts()
    {
        Changed(nameof(Texts));
        foreach (var preview in Accounts)
        {
            preview.RefreshTexts();
        }

        if (_lastReports is not null)
        {
            Report = ReportText(_lastReports);
        }

        if (_lastError is not null)
        {
            Error = TranslatedError();
        }
    }

    private static NewAccountChoice ChoiceOf(AccountPreview preview) => new(preview.Owner, preview.Level);

    // Files without shared rows go to one account per owner, so its level is the one its first file
    // asked. That file may fail, and then a later one makes the account.
    private NewAccountChoice TradeRepublicChoiceOf(AccountPreview preview) =>
        ChoiceOf(Accounts.FirstOrDefault(other => other.TradeRepublicPath is not null && other.IsNew && other.Owner == preview.Owner) ?? preview);

    private void AskEachLevelOnce()
    {
        var asked = new HashSet<AccountOwner>();
        foreach (var preview in Accounts.Where(preview => preview.IsNew && preview.TradeRepublicPath is not null))
        {
            preview.LevelAskedAbove = !asked.Add(preview.Owner);
        }
    }

    // A file that holds rows of an account asks nothing. Otherwise the owner is asked, starting at
    // the person who has a Trade Republic account already.
    private AccountPreview TradeRepublicPreview(VaultSession session, AccountKey key, string path, IReadOnlyList<ImportRow> rows)
    {
        var held = BankImporter.HolderOf(session, rows, key.Currency) is not null;
        var owners = session.ListAccounts()
            .Where(account => account.Bank == Bank.TradeRepublic && account.Currency == key.Currency)
            .Select(account => account.Owner)
            .ToList();
        var preview = new AccountPreview(key, () => Texts)
        {
            IsNew = !held,
            TradeRepublicPath = path,
            OwnersWithAccount = owners.ToHashSet(),
        };
        if (owners.Count > 0)
        {
            preview.OwnerIndex = (int)owners[0];
        }

        return preview;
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
                lines.Add(account.NoPaymentsSaved
                    ? string.Create(CultureInfo.InvariantCulture, $"{account.Account.Iban}: {Texts.NoPaymentsSaved}")
                    : string.Create(CultureInfo.InvariantCulture, $"{account.Account.Iban}: {string.Format(Texts.ImportedReport, account.Imported, account.AlreadyThere)}"));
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

    private static string DateText(DateOnly date) => date.ToString("dd-MM-yyyy", CultureInfo.InvariantCulture);

    private void Changed(string property) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
}

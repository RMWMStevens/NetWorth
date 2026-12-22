using System.ComponentModel;
using NetWorth.DAL;

namespace NetWorth.App;

/// <summary>The states of <see cref="VaultWindow"/>.</summary>
public enum VaultMode
{
    FirstRun,
    Unlock,
    Restore,
    Failed,
}

/// <summary>
/// The logic of the setup window: create the database and show the recovery key once, unlock with
/// the key on paper, or restore a backup. The window only draws what this says.
/// </summary>
public sealed class VaultViewModel : INotifyPropertyChanged
{
    private readonly Vault _vault;
    private readonly Texts _texts;
    private readonly Action? _beforeReplace;
    private readonly VaultMode _startedMode;
    private string? _backupPath;
    private RecoveryKey? _recoveryKey;
    private string _keyInput = "";
    private string? _error;
    private string? _errorBeforeRestore;
    private bool _writtenDown;
    private VaultMode _mode;

    public VaultViewModel(Vault vault, Texts texts, VaultMode mode, string? backupPath = null, Action? beforeReplace = null, string? initialError = null)
    {
        _vault = vault;
        _texts = texts;
        _mode = mode;
        _startedMode = mode;
        _backupPath = backupPath;
        _beforeReplace = beforeReplace;
        _error = initialError;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public Texts Texts => _texts;

    public VaultMode Mode
    {
        get => _mode;
        private set
        {
            _mode = value;
            Changed(nameof(Mode));
            Changed(nameof(IsFirstRun));
            Changed(nameof(IsUnlock));
            Changed(nameof(IsRestore));
            Changed(nameof(IsFailed));
        }
    }

    public bool IsFirstRun => Mode == VaultMode.FirstRun && RecoveryKeyText is null;

    public bool IsKeyShown => Mode == VaultMode.FirstRun && RecoveryKeyText is not null;

    public bool IsUnlock => Mode == VaultMode.Unlock;

    public bool IsRestore => Mode == VaultMode.Restore;

    public bool IsFailed => Mode == VaultMode.Failed;

    public string? RecoveryKeyText { get; private set; }

    public string KeyInput
    {
        get => _keyInput;
        set
        {
            _keyInput = value;
            Changed(nameof(KeyInput));
        }
    }

    public bool WrittenDown
    {
        get => _writtenDown;
        set
        {
            _writtenDown = value;
            Changed(nameof(WrittenDown));
        }
    }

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

    /// <summary>Set when the database is open; the window then closes.</summary>
    public VaultSession? Session { get; private set; }

    /// <summary>Generates and shows a new recovery key. <see cref="Continue"/> creates the database with it.</summary>
    public void Create()
    {
        _recoveryKey = RecoveryKey.Generate();
        RecoveryKeyText = _recoveryKey.ToString();
        Changed(nameof(RecoveryKeyText));
        Changed(nameof(IsFirstRun));
        Changed(nameof(IsKeyShown));
    }

    /// <summary>Creates the database with the shown key, but only after the key is confirmed written down.</summary>
    public void Continue()
    {
        if (!WrittenDown || _recoveryKey is null)
            return;

        try
        {
            _vault.Create(_recoveryKey);
            Session = _vault.OpenWithWindowsKey();
            Changed(nameof(Session));
        }
        catch (Exception error)
        {
            Error = ErrorText.For(_texts, error);
        }
    }

    /// <summary>Opens the database with the key on paper.</summary>
    public void Unlock()
    {
        try
        {
            Session = _vault.OpenWithRecoveryKey(RecoveryKey.Parse(KeyInput));
            Changed(nameof(Session));
        }
        catch (WrongRecoveryKeyException)
        {
            Error = _texts.WrongKey;
        }
        catch (Exception error)
        {
            Error = ErrorText.For(_texts, error);
        }
    }

    /// <summary>Takes a picked backup file and switches to the restore state. <see cref="Cancel"/> brings the error back.</summary>
    public void UseBackup(string path)
    {
        _backupPath = path;
        _errorBeforeRestore = Error;
        Error = null;
        Mode = VaultMode.Restore;
    }

    /// <summary>
    /// Returns true when the window closes. A restore that started from another state goes back to
    /// that state instead, so a wrong pick costs nothing.
    /// </summary>
    public bool Cancel()
    {
        if (Mode == VaultMode.Restore && _startedMode != VaultMode.Restore)
        {
            _backupPath = null;
            Error = _errorBeforeRestore;
            _errorBeforeRestore = null;
            Mode = _startedMode;
            return false;
        }

        return true;
    }

    /// <summary>Replaces the database with the backup, after the key on paper opens it.</summary>
    public void Restore()
    {
        if (_backupPath is null)
            return;

        try
        {
            _vault.Restore(_backupPath, RecoveryKey.Parse(KeyInput), _beforeReplace);
            Session = _vault.OpenWithWindowsKey();
            Changed(nameof(Session));
        }
        catch (WrongRecoveryKeyException)
        {
            Error = _texts.WrongKey;
        }
        catch (Exception error)
        {
            Error = ErrorText.For(_texts, error);
        }
    }

    private void Changed(string property) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
}

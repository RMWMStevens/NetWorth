using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;
using NetWorth.DAL;
using NetWorth.Lib;

namespace NetWorth.Tests;

/// <summary>
/// R7 and R14: the database, its side files, the key files and the backups hold no readable data,
/// the paper key alone opens the data, and a restore brings a backup back.
/// </summary>
public sealed class VaultTests : IDisposable
{
    // Made-up text, recognisable in a file scan. No real data ever reaches a test.
    private const string Marker = "Jane Example payday marker";

    private readonly TempFolder _temp = new();
    private readonly FakeKeyProtector _protector = new();

    public void Dispose() => _temp.Dispose();

    private Vault NewVault(string folder) => FileVault.At(_temp.PathTo(folder), _protector);

    [Fact]
    public void Create_ThenOpenWithWindowsKey_ReadsBackWhatWasWritten()
    {
        var vault = NewVault("data");
        vault.Create(RecoveryKey.Generate());

        using (var session = vault.OpenWithWindowsKey())
        {
            session.AddMetaValue(new MetaValue { Key = "mark", Value = Marker });
        }

        using var reopened = vault.OpenWithWindowsKey();
        Assert.Equal(Marker, reopened.FindMetaValue("mark")?.Value);
    }

    [Fact]
    public void Files_WhileOpenAndAfterClose_HoldNoReadableText()
    {
        var vault = NewVault("data");
        vault.Create(RecoveryKey.Generate());

        using (var session = vault.OpenWithWindowsKey())
        {
            session.AddMetaValue(new MetaValue { Key = "mark", Value = Marker });
            // Scan while the connection is open too: no plaintext may land in the file while it is in use.
            AssertNoReadableText(_temp.PathTo("data"), Marker);
        }

        AssertNoReadableText(_temp.PathTo("data"), Marker);
    }

    [Fact]
    public void Files_HoldNeitherTheDatabaseKeyNorTheRecoveryKey()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("DPAPI exists on Windows only.");
            return;
        }

        // Real DPAPI, not the reversing fake: with the fake, key.dpapi holds the reversed key and a
        // scan for the raw bytes still passes. Search the data folder and the backup for the raw
        // bytes of both keys and for their text forms.
        var protector = new DpapiKeyProtector();
        var vault = FileVault.At(_temp.PathTo("data"), protector);
        var recoveryKey = RecoveryKey.Generate();
        vault.Create(recoveryKey);
        var databaseKey = KeyFile.ReadDpapi(_temp.PathTo("data"), protector);
        var backup = vault.Backup(_temp.PathTo("backups"));
        var recoveryBytes = Convert.FromHexString(recoveryKey.ToString().Replace("-", ""));

        foreach (var file in Directory.GetFiles(_temp.PathTo("data")).Append(backup))
        {
            var bytes = ReadShared(file);
            var name = Path.GetFileName(file);
            Assert.False(Contains(bytes, databaseKey), $"{name} holds the database key");
            Assert.False(Contains(bytes, recoveryBytes), $"{name} holds the recovery key");
            Assert.False(Contains(bytes, Encoding.UTF8.GetBytes(recoveryKey.ToString())), $"{name} holds the recovery key as text");
            Assert.False(Contains(bytes, Encoding.UTF8.GetBytes(Convert.ToHexString(databaseKey))), $"{name} holds the database key as hex");
        }
    }

    [Fact]
    public void OpenWithRecoveryKey_WithoutTheWindowsKeyFile_OpensTheData()
    {
        var vault = NewVault("data");
        var recoveryKey = RecoveryKey.Generate();
        vault.Create(recoveryKey);
        using (var session = vault.OpenWithWindowsKey())
        {
            session.AddMetaValue(new MetaValue { Key = "mark", Value = Marker });
        }

        // A new PC: the database and the paper-key file come along, the Windows key file does not.
        var newPc = _temp.PathTo("newpc");
        Directory.CreateDirectory(newPc);
        File.Copy(_temp.PathTo("data/networth.db"), Path.Combine(newPc, "networth.db"));
        File.Copy(_temp.PathTo("data/key.recovery"), Path.Combine(newPc, "key.recovery"));

        using var opened = NewVault("newpc").OpenWithRecoveryKey(recoveryKey);
        Assert.Equal(Marker, opened.FindMetaValue("mark")?.Value);
        // The Windows key file is written again for this PC.
        Assert.True(File.Exists(Path.Combine(newPc, "key.dpapi")));
    }

    [Fact]
    public void OpenWithRecoveryKey_WrongKey_Throws()
    {
        var vault = NewVault("data");
        vault.Create(RecoveryKey.Generate());

        Assert.Throws<WrongRecoveryKeyException>(() => vault.OpenWithRecoveryKey(RecoveryKey.Generate()));
    }

    [Fact]
    public void OpenWithWindowsKey_KeyFileTampered_Throws()
    {
        var vault = NewVault("data");
        vault.Create(RecoveryKey.Generate());
        File.WriteAllBytes(_temp.PathTo("data/key.dpapi"), RandomNumberGenerator.GetBytes(64));

        Assert.ThrowsAny<Exception>(() => vault.OpenWithWindowsKey());
    }

    [Fact]
    public void OpenWithRecoveryKey_WhenTheKeyWriteFails_LeavesNoOpenFile()
    {
        var protector = new FakeKeyProtector();
        var vault = FileVault.At(_temp.PathTo("data"), protector);
        var recoveryKey = RecoveryKey.Generate();
        vault.Create(recoveryKey);
        protector.ThrowOnProtect = true;

        Assert.ThrowsAny<Exception>(() => vault.OpenWithRecoveryKey(recoveryKey));

        // An undisposed session would keep the file open and block this delete on Windows.
        File.Delete(_temp.PathTo("data/networth.db"));
    }

    [Fact]
    public void Database_WithoutAnyKey_RefusesToRead()
    {
        var vault = NewVault("data");
        vault.Create(RecoveryKey.Generate());
        using (var session = vault.OpenWithWindowsKey())
        {
            session.AddMetaValue(new MetaValue { Key = "mark", Value = Marker });
        }

        // No key at all: error 26 proves the file is encrypted, not only kept behind a key check.
        using var connection = new SqliteConnection($"Data Source={_temp.PathTo("data/networth.db")};Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT count(*) FROM sqlite_master";
        var error = Assert.Throws<SqliteException>(() => command.ExecuteScalar());
        Assert.Equal(26, error.SqliteErrorCode);
    }

    [Fact]
    public void Create_WithAnExistingDatabase_Refuses()
    {
        var vault = NewVault("data");
        vault.Create(RecoveryKey.Generate());

        var error = Assert.Throws<KnownErrorException>(() => vault.Create(RecoveryKey.Generate()));
        Assert.Equal(ErrorKind.DatabaseExists, error.Kind);
    }

    [Fact]
    public void Backup_WhileAnotherSessionIsOpen_WritesOneEncryptedFile()
    {
        var vault = NewVault("data");
        var recoveryKey = RecoveryKey.Generate();
        vault.Create(recoveryKey);
        using var session = vault.OpenWithWindowsKey();
        session.AddMetaValue(new MetaValue { Key = "mark", Value = Marker });

        var path = vault.Backup(_temp.PathTo("backups"));

        Assert.Equal("backups", Path.GetFileName(Path.GetDirectoryName(path)));
        Assert.StartsWith("networth-", Path.GetFileName(path));
        Assert.EndsWith(".bak", path);
        AssertNoReadableText(Path.GetDirectoryName(path)!, Marker, recoveryKey.ToString());
    }

    [Fact]
    public void Backup_Twice_KeepsBothFiles()
    {
        var vault = NewVault("data");
        vault.Create(RecoveryKey.Generate());

        var first = vault.Backup(_temp.PathTo("backups"));
        var second = vault.Backup(_temp.PathTo("backups"));

        Assert.NotEqual(first, second);
        Assert.True(File.Exists(first));
        Assert.True(File.Exists(second));
    }

    [Fact]
    public void Backup_IntoAFolderWithAQuote_WritesTheFile()
    {
        var vault = NewVault("data");
        vault.Create(RecoveryKey.Generate());

        var path = vault.Backup(_temp.PathTo("backups with ' quote"));

        Assert.True(File.Exists(path));
    }

    [Fact]
    public void Restore_OnANewPc_WithOnlyThePaperKey_BringsTheDataBack()
    {
        var vault = NewVault("data");
        var recoveryKey = RecoveryKey.Generate();
        vault.Create(recoveryKey);
        using (var session = vault.OpenWithWindowsKey())
        {
            session.AddMetaValue(new MetaValue { Key = "mark", Value = Marker });
        }

        var backup = vault.Backup(_temp.PathTo("backups"));

        // A new PC: an empty data folder, the backup file and the key on paper.
        var newPc = NewVault("newpc");
        Assert.False(newPc.Exists);
        newPc.Restore(backup, recoveryKey);

        using var opened = newPc.OpenWithWindowsKey();
        Assert.Equal(Marker, opened.FindMetaValue("mark")?.Value);
    }

    [Fact]
    public void Restore_WrongKey_ChangesNothing()
    {
        var vault = NewVault("data");
        var recoveryKey = RecoveryKey.Generate();
        vault.Create(recoveryKey);
        using (var session = vault.OpenWithWindowsKey())
        {
            session.AddMetaValue(new MetaValue { Key = "mark", Value = Marker });
        }

        var backup = vault.Backup(_temp.PathTo("backups"));
        var before = HashesOf(_temp.PathTo("data"));

        Assert.Throws<WrongRecoveryKeyException>(() => vault.Restore(backup, RecoveryKey.Generate()));

        Assert.Equal(before, HashesOf(_temp.PathTo("data")));
    }

    [Fact]
    public void Restore_DamagedBackup_ChangesNothing()
    {
        var vault = NewVault("data");
        var recoveryKey = RecoveryKey.Generate();
        vault.Create(recoveryKey);
        var backup = vault.Backup(_temp.PathTo("backups"));
        var before = HashesOf(_temp.PathTo("data"));

        var bytes = File.ReadAllBytes(backup);
        bytes[10] ^= 0xFF; // Inside the wrapped key, so the paper key does not fit it.
        var damaged = _temp.PathTo("backups/damaged.bak");
        File.WriteAllBytes(damaged, bytes);

        Assert.Throws<WrongRecoveryKeyException>(() => vault.Restore(damaged, recoveryKey));
        Assert.Equal(before, HashesOf(_temp.PathTo("data")));
    }

    [Fact]
    public void Restore_DamagedPageInTheMiddle_ChangesNothing()
    {
        var vault = NewVault("data");
        var recoveryKey = RecoveryKey.Generate();
        vault.Create(recoveryKey);
        using (var session = vault.OpenWithWindowsKey())
        {
            for (var number = 0; number < 200; number++)
            {
                session.AddMetaValue(new MetaValue { Key = $"mark{number}", Value = Marker });
            }
        }

        var backup = vault.Backup(_temp.PathTo("backups"));
        var before = HashesOf(_temp.PathTo("data"));

        // Damage a page in the middle of the database copy, past the header and past the schema
        // page: opening alone does not see this, only a check of every page does.
        var bytes = File.ReadAllBytes(backup);
        var middle = bytes.Length / 2;
        for (var index = middle; index < middle + 4096 && index < bytes.Length; index++)
        {
            bytes[index] ^= 0xFF;
        }

        var damaged = _temp.PathTo("backups/damaged.bak");
        File.WriteAllBytes(damaged, bytes);

        Assert.Throws<InvalidDataException>(() => vault.Restore(damaged, recoveryKey));
        Assert.Equal(before, HashesOf(_temp.PathTo("data")));
    }

    [Fact]
    public void Restore_BackupFromANewerApp_ChangesNothing()
    {
        var vault = NewVault("data");
        var recoveryKey = RecoveryKey.Generate();
        vault.Create(recoveryKey);
        using (var session = vault.OpenWithWindowsKey())
        {
            session.AddMetaValue(new MetaValue { Key = "mark", Value = Marker });
            // One schema script more than this app knows: what a backup from a newer app looks like.
            using var command = session.Connection.CreateCommand();
            command.CommandText = "PRAGMA user_version = 14";
            command.ExecuteNonQuery();
        }

        // Wrap the database file as a backup, the way Backup does after VACUUM INTO.
        var backup = _temp.PathTo("backups/newer.bak");
        Directory.CreateDirectory(_temp.PathTo("backups"));
        BackupFile.Write(backup, KeyFile.ReadRecoveryBlob(_temp.PathTo("data")), File.ReadAllBytes(_temp.PathTo("data/networth.db")));
        var before = HashesOf(_temp.PathTo("data"));
        var replaceStarted = false;

        var error = Assert.Throws<KnownErrorException>(() => vault.Restore(backup, recoveryKey, () => replaceStarted = true));

        Assert.Equal(ErrorKind.DatabaseNewerThanApp, error.Kind);
        Assert.False(replaceStarted, "beforeReplace ran before the copy was proven good");
        Assert.Equal(before, HashesOf(_temp.PathTo("data")));
    }

    [Fact]
    public void Restore_NotABackup_ThrowsAndChangesNothing()
    {
        var vault = NewVault("data");
        var recoveryKey = RecoveryKey.Generate();
        vault.Create(recoveryKey);
        var before = HashesOf(_temp.PathTo("data"));
        var text = _temp.PathTo("notes.bak");
        File.WriteAllText(text, "this is not a backup");

        var error = Assert.Throws<KnownErrorException>(() => vault.Restore(text, recoveryKey));
        Assert.Equal(ErrorKind.NotABackup, error.Kind);
        Assert.Equal(before, HashesOf(_temp.PathTo("data")));
    }

    [Fact]
    public void Restore_WhenTheKeyWriteFails_PutsTheOldSetBack()
    {
        var protector = new FakeKeyProtector();
        var vault = FileVault.At(_temp.PathTo("data"), protector);
        var recoveryKey = RecoveryKey.Generate();
        vault.Create(recoveryKey);
        using (var session = vault.OpenWithWindowsKey())
        {
            session.AddMetaValue(new MetaValue { Key = "mark", Value = Marker });
        }

        var backup = vault.Backup(_temp.PathTo("backups"));
        var before = HashesOf(_temp.PathTo("data"));
        protector.ThrowOnProtect = true;

        Assert.ThrowsAny<Exception>(() => vault.Restore(backup, recoveryKey));

        // The old database and both key files are back, byte for byte, and no temp file is left.
        Assert.Equal(before, HashesOf(_temp.PathTo("data")));
    }

    [Fact]
    public void Restore_WhenTheKeyWriteFails_OnAnEmptyFolder_LeavesNothing()
    {
        var protector = new FakeKeyProtector();
        var vault = FileVault.At(_temp.PathTo("data"), protector);
        var recoveryKey = RecoveryKey.Generate();
        vault.Create(recoveryKey);
        var backup = vault.Backup(_temp.PathTo("backups"));

        // A new PC: an empty data folder, and the first key write fails after the database moved in.
        var newPc = FileVault.At(_temp.PathTo("newpc"), protector);
        protector.ThrowOnProtect = true;

        Assert.ThrowsAny<Exception>(() => newPc.Restore(backup, recoveryKey));

        Assert.False(newPc.Exists);
        Assert.Empty(Directory.GetFiles(_temp.PathTo("newpc")));
    }

    [Fact]
    public void PutBackAsideFiles_WhenTheOriginalExists_LeavesTheAsideAlone()
    {
        var vault = NewVault("data");
        vault.Create(RecoveryKey.Generate());
        // A crash after the new set opened, before the asides were deleted: both are there.
        var aside = _temp.PathTo("data/networth.db.old-abc123");
        File.Copy(_temp.PathTo("data/networth.db"), aside);

        vault.PutBackAsideFiles();

        Assert.True(File.Exists(aside));
        Assert.True(File.Exists(_temp.PathTo("data/networth.db")));
    }

    [Fact]
    public void Vault_AndBackup_InsideAGitFolder_AreRefused()
    {
        Directory.CreateDirectory(_temp.PathTo("clone/.git"));

        var vaultError = Assert.Throws<KnownErrorException>(() => NewVault("clone/data"));
        Assert.Equal(ErrorKind.InsideGitFolder, vaultError.Kind);
        var vault = NewVault("data");
        vault.Create(RecoveryKey.Generate());
        var backupError = Assert.Throws<KnownErrorException>(() => vault.Backup(_temp.PathTo("clone")));
        Assert.Equal(ErrorKind.InsideGitFolder, backupError.Kind);
    }

    [Fact]
    public void Backup_IntoAStackFolder_IsRefused()
    {
        var stackFolders = DataPath.StackSyncFolders().ToList();
        if (stackFolders.Count == 0)
        {
            Assert.Skip("No STACK client config on this PC.");
            return;
        }

        var vault = NewVault("data");
        vault.Create(RecoveryKey.Generate());

        // Refused before anything is written into the synced folder.
        var error = Assert.Throws<KnownErrorException>(() => vault.Backup(stackFolders[0]));
        Assert.Equal(ErrorKind.InsideStackFolder, error.Kind);
    }

    [Fact]
    public void DpapiKeyProtector_ProtectThenUnprotect_RoundTrips()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("DPAPI exists on Windows only.");
            return;
        }

        var protector = new DpapiKeyProtector();
        var data = RandomNumberGenerator.GetBytes(32);

        Assert.Equal(data, protector.Unprotect(protector.Protect(data)));
    }

    [Fact]
    public void Open_TheAppsVault_WaitsForTheDiskAndKeepsAJournalFile()
    {
        var vault = new Vault(_temp.PathTo("data"), _protector);
        vault.Create(RecoveryKey.Generate());

        using var session = vault.OpenWithWindowsKey();

        // SQLite's own defaults, what the app had before the tests got a setting of their own.
        Assert.Equal("2", Pragma(session, "synchronous"));
        Assert.Equal("delete", Pragma(session, "journal_mode"));
    }

    [Fact]
    public void Open_ATestVault_DoesNotWaitForTheDiskAndKeepsTheJournalInMemory()
    {
        var vault = NewVault("data");
        var recoveryKey = RecoveryKey.Generate();
        vault.Create(recoveryKey);

        using var session = vault.OpenWithRecoveryKey(recoveryKey);

        Assert.Equal("0", Pragma(session, "synchronous"));
        Assert.Equal("memory", Pragma(session, "journal_mode"));
    }

    [SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "The name is a constant in these tests, never user input.")]
    private static string? Pragma(VaultSession session, string name)
    {
        using var command = session.Connection.CreateCommand();
        command.CommandText = $"PRAGMA {name}";
        return Convert.ToString(command.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    // Scans every file in the folder for the texts, as UTF-8 and as UTF-16, also while a
    // connection holds the files open.
    private static void AssertNoReadableText(string folder, params string[] texts)
    {
        foreach (var file in Directory.GetFiles(folder))
        {
            var bytes = ReadShared(file);
            foreach (var text in texts)
            {
                Assert.False(Contains(bytes, Encoding.UTF8.GetBytes(text)), $"{Path.GetFileName(file)} holds a text in UTF-8");
                Assert.False(Contains(bytes, Encoding.Unicode.GetBytes(text)), $"{Path.GetFileName(file)} holds a text in UTF-16");
            }
        }
    }

    private static byte[] ReadShared(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        return bytes;
    }

    private static bool Contains(byte[] haystack, byte[] needle)
    {
        for (var i = 0; i + needle.Length <= haystack.Length; i++)
        {
            var match = true;
            for (var j = 0; j < needle.Length; j++)
            {
                if (haystack[i + j] != needle[j])
                {
                    match = false;
                    break;
                }
            }

            if (match)
                return true;
        }

        return false;
    }

    private static SortedDictionary<string, string> HashesOf(string folder) =>
        new(Directory.GetFiles(folder).ToDictionary(file => Path.GetFileName(file)!, file => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file)))));
}

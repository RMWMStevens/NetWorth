using System.Security.Cryptography;
using Microsoft.Data.Sqlite;
using NetWorth.Lib;

namespace NetWorth.DAL;

/// <summary>
/// The data folder: creates it, opens the database with the Windows sign-in or the recovery key,
/// and makes and restores backups. Every path goes through <see cref="DataPath.OutsideGit"/>, and a
/// backup target through <see cref="DataPath.OutsideStack"/> too, so no data file can land inside a
/// git folder or a folder STACK syncs.
/// </summary>
public sealed class Vault
{
    private const string DatabaseName = "networth.db";

    private readonly string _folder;
    private readonly IKeyProtector _protector;

    public Vault(string dataFolder, IKeyProtector protector)
    {
        _folder = DataPath.OutsideGit(dataFolder);
        _protector = protector;
    }

    /// <summary>
    /// For tests only, so a test run writes less to the SSD: the database does not wait for the disk
    /// and keeps its journal in memory. A crash can then damage it. Internal, so the app cannot set it.
    /// </summary>
    internal bool UnsafeFastWrites { get; init; }

    /// <summary>The default data folder. LocalApplicationData is not roamed or synced to another PC.</summary>
    public static string DefaultFolder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NetWorth", "data");

    private string DatabasePath => Path.Combine(_folder, DatabaseName);

    private string DpapiPath => Path.Combine(_folder, KeyFile.DpapiName);

    private string RecoveryPath => Path.Combine(_folder, KeyFile.RecoveryName);

    /// <summary>The database file is there. A missing key file leads to the unlock window, not to a new database.</summary>
    public bool Exists => File.Exists(DatabasePath);

    /// <summary>
    /// Puts back the set of a restore that stopped after moving the old files aside (a crash, a
    /// killed process). An aside file is the original name plus ".old-" and goes back when the
    /// original is missing; an aside next to an existing original is left alone. Runs at start,
    /// before the start window is chosen.
    /// </summary>
    public void PutBackAsideFiles()
    {
        if (!Directory.Exists(_folder))
        {
            return;
        }

        foreach (var original in new[] { DatabasePath, DpapiPath, RecoveryPath })
        {
            if (File.Exists(original))
            {
                continue;
            }

            var aside = Directory.GetFiles(_folder, $"{Path.GetFileName(original)}.old-*").FirstOrDefault();
            if (aside is not null)
            {
                File.Move(aside, original);
            }
        }
    }

    /// <summary>
    /// Creates the data folder, both wrapped keys and the database, with the recovery key the caller
    /// generated and showed. Refuses to touch an existing database file. The database is built under
    /// a temp name and moved into place, so a failure halfway leaves nothing that looks like a database.
    /// </summary>
    public void Create(RecoveryKey recoveryKey)
    {
        if (File.Exists(DatabasePath))
        {
            throw new KnownErrorException(ErrorKind.DatabaseExists, "A database file is already in the data folder. Move the folder away first, or restore a backup.");
        }

        Directory.CreateDirectory(_folder);
        var databaseKey = RandomNumberGenerator.GetBytes(32);
        var building = Path.Combine(_folder, $"networth-{Guid.NewGuid():N}.building");
        try
        {
            using (Open(building, databaseKey))
            {
                // Open applies the schema scripts that have not run yet.
            }

            KeyFile.WriteDpapi(_folder, _protector, databaseKey);
            KeyFile.WriteRecovery(_folder, recoveryKey, databaseKey);
            File.Move(building, DatabasePath);
        }
        finally
        {
            File.Delete(building);
        }
    }

    /// <summary>Opens the database with the key the Windows sign-in protected. Throws when that fails.</summary>
    public VaultSession OpenWithWindowsKey() => Open(DatabasePath, KeyFile.ReadDpapi(_folder, _protector));

    /// <summary>
    /// Opens the database with the recovery key on paper and protects the key with Windows again.
    /// Throws <see cref="WrongRecoveryKeyException"/> when the key does not fit.
    /// </summary>
    public VaultSession OpenWithRecoveryKey(RecoveryKey recoveryKey)
    {
        var databaseKey = KeyFile.ReadRecovery(_folder, recoveryKey);
        var session = Open(DatabasePath, databaseKey);
        try
        {
            KeyFile.WriteDpapi(_folder, _protector, databaseKey);
            return session;
        }
        catch
        {
            // An undisposed session keeps the database file open and can block a later restore.
            session.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Writes one encrypted backup file into a folder and returns its path. The copy stays encrypted
    /// with the database key; the header carries that key wrapped for the recovery key on paper, so
    /// making a backup needs no typing. A failed backup leaves earlier backups untouched.
    /// </summary>
    public string Backup(string targetFolder)
    {
        var folder = DataPath.OutsideStack(DataPath.OutsideGit(targetFolder));
        Directory.CreateDirectory(folder);
        var path = FreeName(folder);
        var copy = Path.Combine(folder, $"networth-{Guid.NewGuid():N}.copy");
        var temporary = Path.Combine(folder, $"networth-{Guid.NewGuid():N}.tmp");
        try
        {
            using (var session = OpenWithWindowsKey())
            {
                using var command = session.Connection.CreateCommand();
                // VACUUM INTO writes a compact copy that stays encrypted with the same key. The path
                // goes in as a parameter, so a quote in it needs no escaping.
                command.CommandText = "VACUUM INTO $path";
                var parameter = command.CreateParameter();
                parameter.ParameterName = "$path";
                parameter.Value = copy;
                command.Parameters.Add(parameter);
                command.ExecuteNonQuery();
            }

            BackupFile.Write(temporary, KeyFile.ReadRecoveryBlob(_folder), File.ReadAllBytes(copy));
            File.Move(temporary, path);
            return path;
        }
        finally
        {
            File.Delete(copy);
            File.Delete(temporary);
        }
    }

    /// <summary>
    /// Replaces the database with a backup, opened with the recovery key on paper. The copy is
    /// opened and integrity-checked before anything changes, so a wrong key or a damaged file
    /// leaves the data alone. <paramref name="beforeReplace"/> runs after that verification and
    /// before the replace, so the caller can close its open session only when the copy is proven
    /// good. The old database and key files stay under a temp name until the new set is written
    /// and opens, and go back when a write fails; a file that did not exist before the restore is
    /// deleted again. The key files are wrapped again for this PC.
    /// </summary>
    public void Restore(string backupFile, RecoveryKey recoveryKey, Action? beforeReplace = null)
    {
        var path = DataPath.OutsideGit(backupFile);
        var (databaseKey, databaseBytes) = BackupFile.Read(path, recoveryKey);
        Directory.CreateDirectory(_folder);
        var verify = Path.Combine(_folder, $"networth-{Guid.NewGuid():N}.verify");
        var setFiles = new[] { DatabasePath, DpapiPath, RecoveryPath };
        var existedBefore = setFiles.Where(File.Exists).ToHashSet();
        var movedAside = new List<(string Aside, string Original)>();
        try
        {
            File.WriteAllBytes(verify, databaseBytes);
            using (var session = Open(verify, databaseKey))
            {
                // The schema scripts run on this temp copy too, so a backup from a newer app fails
                // before anything changes. The integrity check reads every page, so damage anywhere
                // in the copy fails here as well.
                using var command = session.Connection.CreateCommand();
                command.CommandText = "PRAGMA integrity_check";
                if ((string?)command.ExecuteScalar() != "ok")
                {
                    throw new InvalidDataException("The backup is damaged: the integrity check of the copy fails.");
                }
            }

            beforeReplace?.Invoke();

            foreach (var original in new[] { DatabasePath, DpapiPath, RecoveryPath })
            {
                if (File.Exists(original))
                {
                    var aside = $"{original}.old-{Guid.NewGuid():N}";
                    File.Move(original, aside);
                    movedAside.Add((aside, original));
                }
            }

            File.Move(verify, DatabasePath);
            KeyFile.WriteDpapi(_folder, _protector, databaseKey);
            KeyFile.WriteRecovery(_folder, recoveryKey, databaseKey);
            using (OpenWithWindowsKey())
            {
                // The new set is written and opens; only now may the old set go.
            }
        }
        catch
        {
            // A file that was not there before may not stay: on an empty folder (a new PC) nothing
            // puts it back, and the next start would see a half-written set.
            foreach (var file in setFiles)
            {
                if (!existedBefore.Contains(file) && File.Exists(file))
                {
                    File.Delete(file);
                }
            }

            foreach (var (aside, original) in movedAside)
            {
                File.Delete(original);
                File.Move(aside, original);
            }

            throw;
        }
        finally
        {
            File.Delete(verify);
        }

        foreach (var (aside, _) in movedAside)
        {
            File.Delete(aside);
        }
    }

    private VaultSession Open(string databasePath, byte[] databaseKey)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = databasePath, Pooling = false }.ToString());
        try
        {
            connection.Open();
            DatabaseKey.Apply(connection, Convert.ToHexString(databaseKey));
            // Reading the schema proves the key now: a wrong key fails here with error 26, not on a later screen.
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT count(*) FROM sqlite_master";
                command.ExecuteScalar();
            }

            if (UnsafeFastWrites)
            {
                using var command = connection.CreateCommand();
                command.CommandText = "PRAGMA synchronous = OFF; PRAGMA journal_mode = MEMORY";
                command.ExecuteNonQuery();
            }

            Schema.Apply(connection);

            return new VaultSession(connection);
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    private static string FreeName(string folder)
    {
        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
        for (var number = 1; ; number++)
        {
            var name = number == 1 ? $"networth-{stamp}.bak" : $"networth-{stamp}-{number}.bak";
            var path = Path.Combine(folder, name);
            if (!File.Exists(path))
                return path;
        }
    }
}

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using NetWorth.Lib;

namespace NetWorth.DAL;

/// <summary>
/// The data folder: creates it, opens the database with the Windows sign-in or the recovery key,
/// and makes and restores backups. Every path goes through <see cref="DataPath.OutsideGit"/>, so no
/// data file can land inside a git folder.
/// </summary>
public sealed class Vault
{
    private const string DatabaseName = "networth.db";
    private const string SchemaVersionKey = "SchemaVersion";
    private const string SchemaVersion = "1";

    private readonly string _folder;
    private readonly IKeyProtector _protector;

    public Vault(string dataFolder, IKeyProtector protector)
    {
        _folder = DataPath.OutsideGit(dataFolder);
        _protector = protector;
    }

    /// <summary>The default data folder. LocalApplicationData is not roamed or synced to another PC.</summary>
    public static string DefaultFolder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NetWorth", "data");

    private string DatabasePath => Path.Combine(_folder, DatabaseName);

    /// <summary>The database and both wrapped keys are there.</summary>
    public bool Exists => File.Exists(DatabasePath)
        && File.Exists(Path.Combine(_folder, KeyFile.DpapiName))
        && File.Exists(Path.Combine(_folder, KeyFile.RecoveryName));

    /// <summary>
    /// Creates the data folder, both wrapped keys and the database, and returns the recovery key to
    /// write down. Refuses to touch an existing database file. The database is built under a temp
    /// name and moved into place, so a failure halfway leaves nothing that looks like a database.
    /// </summary>
    public RecoveryKey Create()
    {
        if (File.Exists(DatabasePath))
        {
            throw new InvalidOperationException("A database file is already in the data folder. Move the folder away first, or restore a backup.");
        }

        Directory.CreateDirectory(_folder);
        var databaseKey = RandomNumberGenerator.GetBytes(32);
        var recoveryKey = RecoveryKey.Generate();
        var building = Path.Combine(_folder, $"networth-{Guid.NewGuid():N}.building");
        try
        {
            using (var session = Open(building, databaseKey))
            {
                session.Context.Database.EnsureCreated();
                session.Context.MetaValues.Add(new MetaValue { Key = SchemaVersionKey, Value = SchemaVersion });
                session.Context.SaveChanges();
                // WAL lets a reader and a backup copy work next to each other. It persists in the file.
                using var command = session.Context.Database.GetDbConnection().CreateCommand();
                command.CommandText = "PRAGMA journal_mode=WAL";
                command.ExecuteNonQuery();
            }

            KeyFile.WriteDpapi(_folder, _protector, databaseKey);
            KeyFile.WriteRecovery(_folder, recoveryKey, databaseKey);
            File.Move(building, DatabasePath);
            return recoveryKey;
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
        KeyFile.WriteDpapi(_folder, _protector, databaseKey);
        return session;
    }

    /// <summary>
    /// Writes one encrypted backup file into a folder and returns its path. The copy stays encrypted
    /// with the database key; the header carries that key wrapped for the recovery key on paper, so
    /// making a backup needs no typing. A failed backup leaves earlier backups untouched.
    /// </summary>
    // The path is a name this app made (a GUID) in a folder that passed OutsideGit, with quotes escaped.
    [SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "The path is app-made and quote-escaped, never user input.")]
    public string Backup(string targetFolder)
    {
        var folder = DataPath.OutsideGit(targetFolder);
        Directory.CreateDirectory(folder);
        var path = FreeName(folder);
        var copy = Path.Combine(folder, $"networth-{Guid.NewGuid():N}.copy");
        var temporary = Path.Combine(folder, $"networth-{Guid.NewGuid():N}.tmp");
        try
        {
            using (var session = OpenWithWindowsKey())
            {
                using var command = session.Context.Database.GetDbConnection().CreateCommand();
                // VACUUM INTO writes a compact copy that stays encrypted with the same key (proven 2026-12-22).
                // The path is escaped; it comes from this PC, not from a user.
                command.CommandText = $"VACUUM INTO '{copy.Replace("'", "''")}'";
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
    /// verified before anything changes, so a wrong key or a damaged file leaves the data alone.
    /// <paramref name="beforeReplace"/> runs after that verification and before the replace, so the
    /// caller can close its open session only when the copy is proven good. The key files are
    /// wrapped again for this PC.
    /// </summary>
    public void Restore(string backupFile, RecoveryKey recoveryKey, Action? beforeReplace = null)
    {
        var path = DataPath.OutsideGit(backupFile);
        var (databaseKey, databaseBytes) = BackupFile.Read(path, recoveryKey);
        Directory.CreateDirectory(_folder);
        var verify = Path.Combine(_folder, $"networth-{Guid.NewGuid():N}.verify");
        try
        {
            File.WriteAllBytes(verify, databaseBytes);
            // Opening reads the schema: a wrong key or a damaged copy fails here, before anything is replaced.
            using (Open(verify, databaseKey))
            {
            }

            beforeReplace?.Invoke();

            // A pooled connection would keep the old file open and stop the move.
            SqliteConnection.ClearAllPools();
            File.Move(verify, DatabasePath, overwrite: true);
            File.Delete(DatabasePath + "-wal");
            File.Delete(DatabasePath + "-shm");
            KeyFile.WriteDpapi(_folder, _protector, databaseKey);
            KeyFile.WriteRecovery(_folder, recoveryKey, databaseKey);
        }
        finally
        {
            File.Delete(verify);
        }
    }

    private static VaultSession Open(string databasePath, byte[] databaseKey)
    {
        var hexKey = Convert.ToHexString(databaseKey);
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(new SqliteConnectionStringBuilder { DataSource = databasePath, Pooling = false }.ToString())
            .AddInterceptors(new DatabaseKeyInterceptor(hexKey))
            .Options;
        var context = new AppDbContext(options);
        try
        {
            var connection = context.Database.GetDbConnection();
            connection.Open();
            // A manual open raises no interceptor, so the key is applied here as well.
            DatabaseKey.Apply(connection, hexKey);
            // Reading the schema proves the key now: a wrong key fails here with error 26, not on a later screen.
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT count(*) FROM sqlite_master";
            command.ExecuteScalar();
            return new VaultSession(context);
        }
        catch
        {
            context.Dispose();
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

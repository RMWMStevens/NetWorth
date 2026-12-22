using NetWorth.Lib;

namespace NetWorth.DAL;

/// <summary>
/// One backup file: a header with the database key wrapped for the recovery key (copied from
/// <c>key.recovery</c>, so making a backup needs no typing), then the database copy itself, still
/// encrypted with the database key. The paper key and this file alone restore the data.
/// </summary>
internal static class BackupFile
{
    private static readonly byte[] Magic = "NWBACK"u8.ToArray();
    private const byte Version = 1;

    internal static void Write(string path, byte[] recoveryBlob, byte[] databaseBytes)
    {
        using var stream = File.Create(path);
        stream.Write(Magic);
        stream.WriteByte(Version);
        stream.Write(recoveryBlob);
        stream.Write(databaseBytes);
    }

    internal static (byte[] DatabaseKey, byte[] DatabaseBytes) Read(string path, RecoveryKey recoveryKey)
    {
        var bytes = File.ReadAllBytes(path);
        var headerBytes = Magic.Length + 1 + KeyFile.RecoveryBlobBytes;
        // A database is at least one page; less than that is not a backup.
        if (bytes.Length < headerBytes + 512
            || !bytes.AsSpan(0, Magic.Length).SequenceEqual(Magic)
            || bytes[Magic.Length] != Version)
        {
            throw new KnownErrorException(ErrorKind.NotABackup, "That file is not a NetWorth backup.");
        }

        var databaseKey = KeyFile.UnwrapBlob(recoveryKey, bytes[(Magic.Length + 1)..headerBytes]);
        return (databaseKey, bytes[headerBytes..]);
    }
}

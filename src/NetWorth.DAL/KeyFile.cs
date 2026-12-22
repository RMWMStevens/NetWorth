namespace NetWorth.DAL;

/// <summary>
/// The two wrapped copies of the database key in the data folder: <c>key.dpapi</c> for the Windows
/// sign-in, <c>key.recovery</c> for the recovery key on paper. Neither file holds the key itself.
/// </summary>
internal static class KeyFile
{
    internal const string DpapiName = "key.dpapi";
    internal const string RecoveryName = "key.recovery";

    private static readonly byte[] RecoveryMagic = "NWKEY"u8.ToArray();
    private const byte RecoveryVersion = 1;

    // The stored form: own magic, version, then the wrapped key.
    internal static readonly int RecoveryBlobBytes = RecoveryMagic.Length + 1 + KeyWrap.BlobBytes;

    internal static void WriteDpapi(string folder, IKeyProtector protector, byte[] databaseKey) =>
        File.WriteAllBytes(Path.Combine(folder, DpapiName), protector.Protect(databaseKey));

    internal static byte[] ReadDpapi(string folder, IKeyProtector protector) =>
        protector.Unprotect(File.ReadAllBytes(Path.Combine(folder, DpapiName)));

    internal static void WriteRecovery(string folder, RecoveryKey recoveryKey, byte[] databaseKey) =>
        File.WriteAllBytes(Path.Combine(folder, RecoveryName), WrapBlob(recoveryKey, databaseKey));

    /// <summary>The wrapped key as stored, to copy into a backup without knowing the recovery key.</summary>
    internal static byte[] ReadRecoveryBlob(string folder) => File.ReadAllBytes(Path.Combine(folder, RecoveryName));

    internal static byte[] ReadRecovery(string folder, RecoveryKey recoveryKey) =>
        UnwrapBlob(recoveryKey, ReadRecoveryBlob(folder));

    internal static byte[] WrapBlob(RecoveryKey recoveryKey, byte[] databaseKey) =>
        [.. RecoveryMagic, RecoveryVersion, .. KeyWrap.Wrap(recoveryKey, databaseKey)];

    /// <summary>Opens a stored blob, also one copied into a backup. Checks its own magic and version.</summary>
    internal static byte[] UnwrapBlob(RecoveryKey recoveryKey, byte[] blob)
    {
        if (blob.Length != RecoveryBlobBytes
            || !blob.AsSpan(0, RecoveryMagic.Length).SequenceEqual(RecoveryMagic)
            || blob[RecoveryMagic.Length] != RecoveryVersion)
        {
            throw new WrongRecoveryKeyException("The wrapped key has an unknown format.");
        }

        return KeyWrap.Unwrap(recoveryKey, blob[(RecoveryMagic.Length + 1)..]);
    }
}

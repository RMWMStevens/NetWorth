using System.Security.Cryptography;

namespace NetWorth.DAL;

/// <summary>
/// Wraps the database key with the recovery key: AES-256-GCM under a key derived with PBKDF2.
/// The blob is salt (16) + nonce (12) + tag (16) + the wrapped key (32). It is safe to store and
/// to copy into a backup; only the paper key opens it.
/// </summary>
internal static class KeyWrap
{
    internal const int BlobBytes = 16 + 12 + 16 + 32;

    internal static byte[] Wrap(RecoveryKey recoveryKey, byte[] databaseKey)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var nonce = RandomNumberGenerator.GetBytes(12);
        var wrapped = new byte[databaseKey.Length];
        var tag = new byte[16];
        using (var aes = new AesGcm(recoveryKey.WrappingKey(salt), tag.Length))
        {
            aes.Encrypt(nonce, databaseKey, wrapped, tag);
        }

        return [.. salt, .. nonce, .. tag, .. wrapped];
    }

    internal static byte[] Unwrap(RecoveryKey recoveryKey, byte[] blob)
    {
        if (blob.Length != BlobBytes)
        {
            throw new WrongRecoveryKeyException("The wrapped key has an unknown size.");
        }

        var salt = blob[..16];
        var nonce = blob[16..28];
        var tag = blob[28..44];
        var wrapped = blob[44..];
        var databaseKey = new byte[wrapped.Length];
        try
        {
            using var aes = new AesGcm(recoveryKey.WrappingKey(salt), tag.Length);
            aes.Decrypt(nonce, wrapped, tag, databaseKey);
        }
        catch (CryptographicException)
        {
            throw new WrongRecoveryKeyException("The recovery key does not open this data.");
        }

        return databaseKey;
    }
}

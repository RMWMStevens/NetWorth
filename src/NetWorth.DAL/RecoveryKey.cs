using System.Security.Cryptography;

namespace NetWorth.DAL;

/// <summary>
/// The key on paper: 20 random bytes, written as hex in groups of 5. It unwraps the database key
/// when Windows cannot (a new PC, a reset) and it opens a backup on its own. It is never saved.
/// </summary>
public sealed class RecoveryKey
{
    private const int KeyBytes = 20;
    private const int GroupSize = 5;
    internal const int WrappingIterations = 210_000;

    private readonly byte[] _bytes;

    private RecoveryKey(byte[] bytes) => _bytes = bytes;

    /// <summary>A new random key, to write down and keep off the PC.</summary>
    public static RecoveryKey Generate() => new(RandomNumberGenerator.GetBytes(KeyBytes));

    /// <summary>Reads what is typed or copied. Dashes, spaces and case do not matter.</summary>
    public static RecoveryKey Parse(string text)
    {
        var hex = string.Concat(text.Where(character => character is not ('-' or ' '))).ToUpperInvariant();
        byte[] bytes;
        try
        {
            bytes = Convert.FromHexString(hex);
        }
        catch (FormatException error)
        {
            throw new WrongRecoveryKeyException($"That is not a recovery key: {error.Message}");
        }

        if (bytes.Length != KeyBytes)
        {
            throw new WrongRecoveryKeyException($"A recovery key has {KeyBytes * 2} characters in groups of {GroupSize}; this one has {hex.Length}.");
        }

        return new RecoveryKey(bytes);
    }

    public override string ToString()
    {
        var hex = Convert.ToHexString(_bytes);
        return string.Join("-", Enumerable.Range(0, hex.Length / GroupSize).Select(group => hex.Substring(group * GroupSize, GroupSize)));
    }

    /// <summary>The key that wraps and unwraps the database key, derived from this key and a fresh salt.</summary>
    internal byte[] WrappingKey(byte[] salt) =>
        Rfc2898DeriveBytes.Pbkdf2(_bytes, salt, WrappingIterations, HashAlgorithmName.SHA512, 32);
}

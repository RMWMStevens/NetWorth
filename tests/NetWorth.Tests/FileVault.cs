using NetWorth.DAL;

namespace NetWorth.Tests;

/// <summary>
/// A vault for the tests that are about the file, the keys, a backup or a restore: the real
/// encrypted database, without waiting for the disk, to spare the SSD.
/// </summary>
internal static class FileVault
{
    public static Vault At(string folder, IKeyProtector protector) => new(folder, protector) { UnsafeFastWrites = true };
}

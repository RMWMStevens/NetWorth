using System.Security.Cryptography;
using NetWorth.DAL;

namespace NetWorth.Tests;

/// <summary>
/// Stands in for DPAPI where DPAPI cannot run (off Windows, in tests): it reverses the bytes, so a
/// test sees the wrap and the unwrap without any Windows account. <see cref="ThrowOnProtect"/> makes
/// Protect fail, to test what a failing key write leaves behind.
/// </summary>
internal sealed class FakeKeyProtector : IKeyProtector
{
    public bool ThrowOnProtect { get; set; }

    public byte[] Protect(byte[] data) =>
        ThrowOnProtect ? throw new CryptographicException("The protector fails.") : data.Reverse().ToArray();

    public byte[] Unprotect(byte[] data) => data.Reverse().ToArray();
}

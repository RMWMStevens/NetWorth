using NetWorth.DAL;

namespace NetWorth.Tests;

/// <summary>
/// Stands in for DPAPI where DPAPI cannot run (off Windows, in tests): it reverses the bytes, so a
/// test sees the wrap and the unwrap without any Windows account.
/// </summary>
internal sealed class FakeKeyProtector : IKeyProtector
{
    public byte[] Protect(byte[] data) => data.Reverse().ToArray();

    public byte[] Unprotect(byte[] data) => data.Reverse().ToArray();
}

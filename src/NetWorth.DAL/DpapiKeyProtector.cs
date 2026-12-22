using System.Runtime.Versioning;
using System.Security.Cryptography;

namespace NetWorth.DAL;

/// <summary>
/// Protects the database key with the Windows sign-in of this user (DPAPI, per user). Another
/// Windows user cannot open it. A program running as this user can, which the threat model accepts.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class DpapiKeyProtector : IKeyProtector
{
    // Domain separation: this blob is only ever the NetWorth database key.
    private static readonly byte[] Entropy = "NetWorth database key v1"u8.ToArray();

    public byte[] Protect(byte[] data) => ProtectedData.Protect(data, Entropy, DataProtectionScope.CurrentUser);

    public byte[] Unprotect(byte[] data) => ProtectedData.Unprotect(data, Entropy, DataProtectionScope.CurrentUser);
}

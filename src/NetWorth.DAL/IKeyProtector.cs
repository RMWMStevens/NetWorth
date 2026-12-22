namespace NetWorth.DAL;

/// <summary>
/// Protects the database key with the sign-in of this PC's user, so a stolen disk alone does not
/// open the data. The Windows implementation is <see cref="DpapiKeyProtector"/>.
/// </summary>
public interface IKeyProtector
{
    byte[] Protect(byte[] data);

    byte[] Unprotect(byte[] data);
}

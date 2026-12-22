namespace NetWorth.DAL;

/// <summary>An open database. Dispose it before a restore replaces the files.</summary>
public sealed class VaultSession(AppDbContext context) : IDisposable
{
    public AppDbContext Context { get; } = context;

    public void Dispose() => Context.Dispose();
}

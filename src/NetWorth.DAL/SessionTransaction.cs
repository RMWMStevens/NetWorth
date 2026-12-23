namespace NetWorth.DAL;

/// <summary>An atomic unit of work on a session. Dispose without <see cref="Commit"/> rolls the work back.</summary>
public sealed class SessionTransaction : IDisposable
{
    private readonly VaultSession _session;
    private bool _done;

    internal SessionTransaction(VaultSession session) => _session = session;

    public void Commit()
    {
        _session.CommitTransaction();
        _done = true;
    }

    public void Dispose()
    {
        if (!_done)
        {
            _session.RollbackTransaction();
            _done = true;
        }
    }
}

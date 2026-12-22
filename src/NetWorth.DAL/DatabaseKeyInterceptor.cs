using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace NetWorth.DAL;

/// <summary>
/// Applies the database key to every connection EF Core opens itself. A manual open does not raise
/// this interceptor, so <see cref="Vault"/> applies the key there too.
/// </summary>
internal sealed class DatabaseKeyInterceptor(string hexKey) : DbConnectionInterceptor
{
    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData) => DatabaseKey.Apply(connection, hexKey);

    public override Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        DatabaseKey.Apply(connection, hexKey);
        return Task.CompletedTask;
    }
}

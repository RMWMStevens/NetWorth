using Microsoft.EntityFrameworkCore;

namespace NetWorth.DAL;

/// <summary>
/// The encrypted database. The key is applied to every connection by <see cref="DatabaseKeyInterceptor"/>,
/// so no connection string holds it.
/// </summary>
public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<MetaValue> MetaValues => Set<MetaValue>();

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.Entity<MetaValue>(entity =>
        {
            entity.HasKey(value => value.Key);
            entity.Property(value => value.Key).HasMaxLength(100);
            entity.Property(value => value.Value).HasMaxLength(1000);
        });
}

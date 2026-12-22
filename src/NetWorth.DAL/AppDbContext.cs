using Microsoft.EntityFrameworkCore;

namespace NetWorth.DAL;

/// <summary>
/// The encrypted database. <see cref="Vault"/> opens the connection and applies the key to it, so no
/// connection string holds it.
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

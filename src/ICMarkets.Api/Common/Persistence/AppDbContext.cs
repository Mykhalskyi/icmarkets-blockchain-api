using ICMarkets.Api.Common.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ICMarkets.Api.Common.Persistence;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<BlockchainSnapshot> Snapshots => Set<BlockchainSnapshot>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // SQLite has no date type: keep UTC DateTime values as ISO text, which sorts chronologically.
        // (DateTimeOffset cannot be used in ORDER BY with the SQLite provider.)
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<BlockchainSnapshot>(b =>
        {
            b.ToTable("BlockchainSnapshots");
            b.HasKey(x => x.Id);

            // Fees are composed into the snapshot and stored as columns of the same table (null for the other kind of chain).
            b.ComplexProperty(x => x.FeesPerKb, fees =>
            {
                fees.Property(f => f.High).HasColumnName("HighFeePerKb");
                fees.Property(f => f.Medium).HasColumnName("MediumFeePerKb");
                fees.Property(f => f.Low).HasColumnName("LowFeePerKb");
            });
            b.ComplexProperty(x => x.Ethereum, fees =>
            {
                fees.Property(f => f.HighGasPrice).HasColumnName("HighGasPrice");
                fees.Property(f => f.MediumGasPrice).HasColumnName("MediumGasPrice");
                fees.Property(f => f.LowGasPrice).HasColumnName("LowGasPrice");
                fees.Property(f => f.HighPriorityFee).HasColumnName("HighPriorityFee");
                fees.Property(f => f.MediumPriorityFee).HasColumnName("MediumPriorityFee");
                fees.Property(f => f.LowPriorityFee).HasColumnName("LowPriorityFee");
                fees.Property(f => f.BaseFee).HasColumnName("BaseFee");
            });

            b.Property(x => x.ChainKey).IsRequired().HasMaxLength(32);
            b.Property(x => x.Name).IsRequired().HasMaxLength(32);
            b.Property(x => x.Hash).IsRequired().HasMaxLength(128);
            b.Property(x => x.PreviousHash).IsRequired().HasMaxLength(128);
            b.Property(x => x.LatestUrl).IsRequired().HasMaxLength(512);
            b.Property(x => x.PreviousUrl).IsRequired().HasMaxLength(512);
            b.Property(x => x.LastForkHash).HasMaxLength(128);
            b.Property(x => x.RawJson).IsRequired();

            // History queries: one chain, newest first. Id is the tie-breaker of the order and of the paging cursor.
            b.HasIndex(x => new { x.ChainKey, x.CreatedAt, x.Id }).IsDescending(false, true, true);
        });
    }
}

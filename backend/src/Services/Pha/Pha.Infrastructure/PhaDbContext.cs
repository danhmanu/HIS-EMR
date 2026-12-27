using His.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Pha.Domain;

namespace Pha.Infrastructure;

public sealed class PhaDbContext(DbContextOptions<PhaDbContext> options, IServiceProvider services) : HisDbContext(options, services)
{
    public DbSet<Drug> Drugs => Set<Drug>();
    public DbSet<DispenseOrder> DispenseOrders => Set<DispenseOrder>();
    public DbSet<StockMovement> StockMovements => Set<StockMovement>();
}

internal sealed class DrugMap : IEntityTypeConfiguration<Drug>
{
    public void Configure(EntityTypeBuilder<Drug> e)
    {
        e.ToTable("drugs");
        e.Property(x => x.Code).HasMaxLength(30);
        e.HasIndex(x => x.Code).IsUnique();
        e.OwnsChildren(x => x.Batches, "DrugId");
    }
}

internal sealed class StockBatchMap : IEntityTypeConfiguration<StockBatch>
{
    public void Configure(EntityTypeBuilder<StockBatch> e)
    {
        // Chốt chặn cuối ở CSDL cho bất biến tồn kho.
        e.ToTable("stock_batches", t => t.HasCheckConstraint("CK_stock_batches_reserved", "Reserved >= 0 AND Reserved <= OnHand"));
        e.Property(x => x.LotNumber).HasMaxLength(50);
        e.HasIndex("DrugId", nameof(StockBatch.LotNumber)).IsUnique();
    }
}

internal sealed class DispenseOrderMap : IEntityTypeConfiguration<DispenseOrder>
{
    public void Configure(EntityTypeBuilder<DispenseOrder> e)
    {
        e.ToTable("dispense_orders");
        e.Property(x => x.PrescriptionCode).HasMaxLength(20);
        e.Property(x => x.EncounterCode).HasMaxLength(20);
        e.Property(x => x.CancelReason).HasMaxLength(300);
        e.HasIndex(x => new { x.Status, x.CreatedAt });
        e.OwnsChildren(x => x.Lines, "DispenseOrderId");
    }
}

internal sealed class DispenseLineMap : IEntityTypeConfiguration<DispenseLine>
{
    public void Configure(EntityTypeBuilder<DispenseLine> e)
    {
        e.ToTable("dispense_lines");
        e.Property(x => x.DrugCode).HasMaxLength(30);
        e.Property(x => x.Dosage).HasMaxLength(300);
        e.Property(x => x.Reservations).AsJsonList();
    }
}

internal sealed class StockMovementMap : IEntityTypeConfiguration<StockMovement>
{
    public void Configure(EntityTypeBuilder<StockMovement> e)
    {
        e.ToTable("stock_movements");
        e.HasIndex(x => new { x.DrugId, x.At });
    }
}

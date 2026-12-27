using His.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Pay.Domain;

namespace Pay.Infrastructure;

public sealed class PayDbContext(DbContextOptions<PayDbContext> options, IServiceProvider services) : HisDbContext(options, services)
{
    public DbSet<BillingAccount> Accounts => Set<BillingAccount>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<ServicePrice> Prices => Set<ServicePrice>();
}

internal sealed class BillingAccountMap : IEntityTypeConfiguration<BillingAccount>
{
    public void Configure(EntityTypeBuilder<BillingAccount> e)
    {
        e.ToTable("billing_accounts");
        e.Property(x => x.EncounterCode).HasMaxLength(20);
        e.HasIndex(x => x.EncounterCode).IsUnique();
        e.Property(x => x.PatientCode).HasMaxLength(20);
        e.Property(x => x.InsuranceNumber).HasMaxLength(15);
        e.HasIndex(x => x.OpenedAt);
        e.OwnsChildren(x => x.Lines, "AccountId");
        e.OwnsChildren(x => x.Payments, "AccountId");
    }
}

internal sealed class ChargeLineMap : IEntityTypeConfiguration<ChargeLine>
{
    public void Configure(EntityTypeBuilder<ChargeLine> e)
    {
        e.ToTable("charge_lines");
        e.Property(x => x.Code).HasMaxLength(30);
        e.HasIndex(x => x.Status);
    }
}

internal sealed class PaymentMap : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> e)
    {
        e.ToTable("payments");
        e.Property(x => x.Code).HasMaxLength(20);
        e.HasIndex(x => x.Code).IsUnique();
        e.HasIndex(x => x.CreatedAt);
    }
}

internal sealed class ServicePriceMap : IEntityTypeConfiguration<ServicePrice>
{
    public void Configure(EntityTypeBuilder<ServicePrice> e)
    {
        e.ToTable("service_prices");
        e.HasKey(x => x.Code);
        e.Property(x => x.Code).HasMaxLength(30);
    }
}

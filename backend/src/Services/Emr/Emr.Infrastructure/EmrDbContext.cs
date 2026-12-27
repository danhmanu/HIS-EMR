using Emr.Domain;
using His.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Emr.Infrastructure;

public sealed class EmrDbContext(DbContextOptions<EmrDbContext> options, IServiceProvider services) : HisDbContext(options, services)
{
    public DbSet<Patient> Patients => Set<Patient>();
    public DbSet<Encounter> Encounters => Set<Encounter>();
    public DbSet<ServiceOrder> ServiceOrders => Set<ServiceOrder>();
    public DbSet<Prescription> Prescriptions => Set<Prescription>();
    public DbSet<Department> Departments => Set<Department>();
    public DbSet<MedicalService> MedicalServices => Set<MedicalService>();
    public DbSet<IcdCode> IcdCodes => Set<IcdCode>();
    public DbSet<DrugReference> Drugs => Set<DrugReference>();
    public DbSet<AccessLog> AccessLogs => Set<AccessLog>();
}

internal sealed class PatientMap : IEntityTypeConfiguration<Patient>
{
    public void Configure(EntityTypeBuilder<Patient> e)
    {
        e.ToTable("patients");
        e.Property(x => x.Code).HasMaxLength(20);
        e.HasIndex(x => x.Code).IsUnique();
        e.Property(x => x.CitizenId).HasMaxLength(12);
        e.HasIndex(x => x.CitizenId).IsUnique();
        e.HasIndex(x => x.FullName);
        e.Property(x => x.Phone).HasMaxLength(20);
        e.HasIndex(x => x.Phone);
        e.Property(x => x.Address).HasMaxLength(300);
        e.Property(x => x.Allergies).AsJsonList();
        e.OwnsOne(x => x.Insurance, i =>
        {
            i.Property(x => x.Number).HasMaxLength(15);
            i.HasIndex(x => x.Number);
        });
    }
}

internal sealed class EncounterMap : IEntityTypeConfiguration<Encounter>
{
    public void Configure(EntityTypeBuilder<Encounter> e)
    {
        e.ToTable("encounters");
        e.Property(x => x.Code).HasMaxLength(20);
        e.HasIndex(x => x.Code).IsUnique();
        e.HasIndex(x => x.RegisteredAt);
        e.HasOne<Patient>().WithMany().HasForeignKey(x => x.PatientId).OnDelete(DeleteBehavior.Restrict);
        e.Property(x => x.DepartmentCode).HasMaxLength(30);
        e.Property(x => x.ExamServiceCode).HasMaxLength(30);
        e.Property(x => x.Reason).HasMaxLength(500);
        e.Property(x => x.InsuranceNumber).HasMaxLength(15);
        e.Property(x => x.History).HasColumnType("text");
        e.Property(x => x.PhysicalExam).HasColumnType("text");
        e.Property(x => x.TreatmentPlan).HasColumnType("text");
        e.Property(x => x.ContentHash).HasMaxLength(64);
        e.OwnsOne(x => x.Vitals);
        e.OwnsChildren(x => x.Diagnoses, "EncounterId");
        e.OwnsChildren(x => x.Addenda, "EncounterId");
    }
}

internal sealed class DiagnosisMap : IEntityTypeConfiguration<Diagnosis>
{
    public void Configure(EntityTypeBuilder<Diagnosis> e)
    {
        e.ToTable("diagnoses");
        e.Property(x => x.IcdCode).HasMaxLength(10);
        e.Property(x => x.Name).HasMaxLength(300);
    }
}

internal sealed class AddendumMap : IEntityTypeConfiguration<Addendum>
{
    public void Configure(EntityTypeBuilder<Addendum> e)
    {
        e.ToTable("addenda");
        e.Property(x => x.Content).HasColumnType("text");
    }
}

internal sealed class ServiceOrderMap : IEntityTypeConfiguration<ServiceOrder>
{
    public void Configure(EntityTypeBuilder<ServiceOrder> e)
    {
        e.ToTable("service_orders");
        e.HasOne<Encounter>().WithMany().HasForeignKey(x => x.EncounterId).OnDelete(DeleteBehavior.Restrict);
        e.HasIndex(x => new { x.Status, x.OrderedAt });
        e.Property(x => x.ServiceCode).HasMaxLength(30);
        e.Property(x => x.Result).HasColumnType("text");
        e.Property(x => x.Conclusion).HasColumnType("text");
    }
}

internal sealed class PrescriptionMap : IEntityTypeConfiguration<Prescription>
{
    public void Configure(EntityTypeBuilder<Prescription> e)
    {
        e.ToTable("prescriptions");
        e.Property(x => x.Code).HasMaxLength(20);
        e.HasIndex(x => x.Code).IsUnique();
        e.HasOne<Encounter>().WithMany().HasForeignKey(x => x.EncounterId).OnDelete(DeleteBehavior.Restrict);
        e.Property(x => x.Advice).HasMaxLength(1000);
        e.Property(x => x.AllergyOverrideReason).HasMaxLength(500);
        e.Property(x => x.CancelReason).HasMaxLength(300);
        e.OwnsChildren(x => x.Items, "PrescriptionId");
    }
}

internal sealed class PrescriptionItemMap : IEntityTypeConfiguration<PrescriptionItem>
{
    public void Configure(EntityTypeBuilder<PrescriptionItem> e)
    {
        e.ToTable("prescription_items");
        e.Property(x => x.DrugCode).HasMaxLength(30);
        e.Property(x => x.Dosage).HasMaxLength(300);
    }
}

internal sealed class CatalogMaps : IEntityTypeConfiguration<Department>, IEntityTypeConfiguration<MedicalService>,
    IEntityTypeConfiguration<IcdCode>, IEntityTypeConfiguration<DrugReference>, IEntityTypeConfiguration<AccessLog>
{
    public void Configure(EntityTypeBuilder<Department> e) { e.ToTable("departments"); e.HasKey(x => x.Code); e.Property(x => x.Code).HasMaxLength(30); }
    public void Configure(EntityTypeBuilder<MedicalService> e) { e.ToTable("medical_services"); e.HasKey(x => x.Code); e.Property(x => x.Code).HasMaxLength(30); }

    public void Configure(EntityTypeBuilder<IcdCode> e)
    {
        e.ToTable("icd10_codes");
        e.HasKey(x => x.Code);
        e.Property(x => x.Code).HasMaxLength(10);
        e.Property(x => x.Name).HasMaxLength(300);
    }

    public void Configure(EntityTypeBuilder<DrugReference> e) { e.ToTable("drug_references"); e.HasKey(x => x.Code); e.Property(x => x.Code).HasMaxLength(30); }

    public void Configure(EntityTypeBuilder<AccessLog> e)
    {
        e.ToTable("access_logs");
        e.HasIndex(x => new { x.SubjectId, x.At });
    }
}

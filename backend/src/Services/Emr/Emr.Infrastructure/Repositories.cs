using Emr.Application;
using Emr.Domain;
using His.Application;
using His.Infrastructure;
using His.SharedKernel;
using Microsoft.EntityFrameworkCore;

namespace Emr.Infrastructure;

internal sealed class PatientRepository(EmrDbContext db) : Repository<Patient>(db), IPatientRepository;

internal sealed class EncounterRepository(EmrDbContext db) : Repository<Encounter>(db), IEncounterRepository
{
    protected override IQueryable<Encounter> Query => base.Query.Include(x => x.Diagnoses).Include(x => x.Addenda).AsSplitQuery();
}

internal sealed class ServiceOrderRepository(EmrDbContext db) : Repository<ServiceOrder>(db), IServiceOrderRepository
{
    public async Task<IReadOnlyList<ServiceOrder>> ByEncounterAsync(Guid encounterId, CancellationToken ct) =>
        await Query.Where(x => x.EncounterId == encounterId).OrderBy(x => x.OrderedAt).ToListAsync(ct);
}

internal sealed class PrescriptionRepository(EmrDbContext db) : Repository<Prescription>(db), IPrescriptionRepository
{
    protected override IQueryable<Prescription> Query => base.Query.Include(x => x.Items);

    public async Task<IReadOnlyList<Prescription>> ByEncounterAsync(Guid encounterId, CancellationToken ct) =>
        await Query.Where(x => x.EncounterId == encounterId).OrderBy(x => x.IssuedAt).ToListAsync(ct);
}

internal sealed class CatalogRepository(EmrDbContext db) : ICatalogRepository
{
    public async Task<Department> DepartmentAsync(string? code, CancellationToken ct) =>
        await db.Departments.FindAsync([code ?? ""], ct) ?? throw new NotFoundException("phòng khám");

    public async Task<MedicalService> ServiceAsync(string? code, CancellationToken ct) =>
        await db.MedicalServices.FindAsync([code ?? ""], ct) ?? throw new NotFoundException($"dịch vụ {code}");

    public async Task<IcdCode> IcdAsync(string? code, CancellationToken ct) =>
        await db.IcdCodes.FindAsync([code ?? ""], ct) ?? throw new NotFoundException($"mã ICD-10 {code}");

    public async Task<DrugReference?> DrugAsync(string code, CancellationToken ct) => await db.Drugs.FindAsync([code], ct);
    public void AddDrug(DrugReference drug) => db.Drugs.Add(drug);
}

internal sealed class AccessAudit(EmrDbContext db, ICurrentUser user) : IAccessAudit
{
    public void Record(string action, Guid subjectId) => db.AccessLogs.Add(new AccessLog(user.UserName, user.FullName, action, subjectId));
}

internal sealed class EmrQueries(EmrDbContext db) : IEmrQueries
{
    private const int PageSize = 100;

    public async Task<IReadOnlyList<PatientDto>> SearchPatientsAsync(string? search, CancellationToken ct)
    {
        var q = db.Patients.AsNoTracking();
        if (search?.Trim() is { Length: > 0 } s)
            q = q.Where(p => p.FullName.Contains(s) || p.Code == s || p.Phone == s || p.CitizenId == s || p.Insurance!.Number == s);
        return (await q.OrderByDescending(p => p.CreatedAt).Take(50).ToListAsync(ct)).Select(PatientDto.From).ToList();
    }

    public async Task<IReadOnlyList<EncounterSummaryDto>> EncountersAsync(EncounterFilter f, CancellationToken ct)
    {
        var q = from e in db.Encounters.AsNoTracking()
                join p in db.Patients on e.PatientId equals p.Id
                join d in db.Departments on e.DepartmentCode equals d.Code
                select new { e, p, d };
        if (f.Status is { } status) q = q.Where(x => x.e.Status == status);
        if (f.DepartmentCode is { Length: > 0 } dept) q = q.Where(x => x.e.DepartmentCode == dept);
        if (f.PatientId is { } pid) q = q.Where(x => x.e.PatientId == pid);
        if (f.Date is { } date)
        {
            var from = date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc).AddHours(-7);
            var to = from.AddDays(1);
            q = q.Where(x => x.e.RegisteredAt >= from && x.e.RegisteredAt < to);
        }
        if (f.Search?.Trim() is { Length: > 0 } s) q = q.Where(x => x.p.FullName.Contains(s) || x.p.Code == s || x.e.Code == s);
        return await q.OrderByDescending(x => x.e.RegisteredAt).Take(PageSize)
            .Select(x => new EncounterSummaryDto(x.e.Id, x.e.Code, x.p.Id, x.p.Code, x.p.FullName, x.p.DateOfBirth, x.p.Gender, x.d.Name,
                x.e.Reason, x.e.IsEmergency, x.e.CoveragePercent, x.e.Status, x.e.RegisteredAt, x.e.DoctorName,
                x.e.Diagnoses.Where(g => g.IsPrimary).Select(g => g.IcdCode + " - " + g.Name).FirstOrDefault()))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<WorklistItemDto>> WorklistAsync(ServiceOrderStatus? status, CancellationToken ct) =>
        await (from o in db.ServiceOrders.AsNoTracking()
               join e in db.Encounters on o.EncounterId equals e.Id
               join p in db.Patients on e.PatientId equals p.Id
               where status == null || o.Status == status
               orderby o.OrderedAt descending
               select new WorklistItemDto(o.Id, e.Id, e.Code, p.Code, p.FullName, o.ServiceCode, o.ServiceName, o.Category, o.Quantity,
                   o.Status, o.RequiresPrepayment, o.OrderedBy, o.OrderedAt, o.Result, o.Conclusion)).Take(PageSize).ToListAsync(ct);

    public async Task<CatalogsDto> CatalogsAsync(CancellationToken ct) => new(
        await db.Departments.OrderBy(d => d.Name).Select(d => new DepartmentDto(d.Code, d.Name)).ToListAsync(ct),
        await db.MedicalServices.OrderBy(s => s.Code).Select(s => new ServiceDto(s.Code, s.Name, s.Category)).ToListAsync(ct));

    public async Task<IReadOnlyList<IcdDto>> SearchIcdAsync(string? search, CancellationToken ct)
    {
        var s = search?.Trim() ?? "";
        return await db.IcdCodes.Where(i => i.Code.StartsWith(s) || i.Name.Contains(s)).OrderBy(i => i.Code).Take(20)
            .Select(i => new IcdDto(i.Code, i.Name)).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<DrugDto>> SearchDrugsAsync(string? search, CancellationToken ct)
    {
        var s = search?.Trim() ?? "";
        return await db.Drugs.Where(d => d.IsActive && (d.Code.StartsWith(s) || d.Name.Contains(s) || d.ActiveIngredient.Contains(s)))
            .OrderBy(d => d.Name).Take(20).Select(d => new DrugDto(d.Code, d.Name, d.ActiveIngredient, d.Unit)).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<AccessLogDto>> AccessLogAsync(Guid subjectId, CancellationToken ct) =>
        await db.AccessLogs.Where(a => a.SubjectId == subjectId).OrderByDescending(a => a.At).Take(PageSize)
            .Select(a => new AccessLogDto(a.UserName, a.FullName, a.Action, a.At)).ToListAsync(ct);
}

using Emr.Domain;
using His.Application;
using His.SharedKernel;

namespace Emr.Application;

public sealed record RegisterEncounter(Guid PatientId, string? DepartmentCode, string? ExamServiceCode, string? Reason,
    bool IsEmergency, bool UseInsurance) : IRequest<Guid>;

public sealed record VitalsInput(decimal? Temperature, int? Pulse, int? Systolic, int? Diastolic, int? RespiratoryRate,
    int? SpO2, decimal? HeightCm, decimal? WeightKg);
public sealed record RecordVitals(Guid Id, VitalsInput Input) : IRequest<Guid>;
public sealed record StartEncounter(Guid Id) : IRequest<Guid>;

public sealed record DiagnosisInput(string? IcdCode, bool IsPrimary);
public sealed record ExaminationInput(string? History, string? PhysicalExam, string? TreatmentPlan, IReadOnlyList<DiagnosisInput>? Diagnoses);
public sealed record RecordExamination(Guid Id, ExaminationInput Input) : IRequest<Guid>;

public sealed record SignEncounter(Guid Id) : IRequest<Guid>;
public sealed record AddAddendum(Guid Id, string? Content) : IRequest<Guid>;
public sealed record CancelEncounter(Guid Id) : IRequest<Guid>;
public sealed record GetEncounter(Guid Id) : IRequest<EncounterDetailDto>;

internal sealed class EncounterHandlers(
    IEncounterRepository encounters, IPatientRepository patients, IServiceOrderRepository orders, IPrescriptionRepository prescriptions,
    ICatalogRepository catalogs, ICodeGenerator codes, ICurrentUser user, IAccessAudit audit, IUnitOfWork uow) :
    IRequestHandler<RegisterEncounter, Guid>, IRequestHandler<RecordVitals, Guid>, IRequestHandler<StartEncounter, Guid>,
    IRequestHandler<RecordExamination, Guid>, IRequestHandler<SignEncounter, Guid>, IRequestHandler<AddAddendum, Guid>,
    IRequestHandler<CancelEncounter, Guid>, IRequestHandler<GetEncounter, EncounterDetailDto>
{
    public async Task<Guid> HandleAsync(RegisterEncounter r, CancellationToken ct)
    {
        var patient = await patients.GetAsync(r.PatientId, "người bệnh", ct);
        var department = await catalogs.DepartmentAsync(r.DepartmentCode, ct);
        var service = await catalogs.ServiceAsync(r.ExamServiceCode, ct);
        Guard.Against(service.Category != ServiceCategory.Exam, "Dịch vụ khám không hợp lệ.");
        var encounter = Encounter.Register(await codes.NextAsync("BA", ct), patient, department.Code, service.Code, r.Reason,
            r.IsEmergency, r.UseInsurance);
        encounters.Add(encounter);
        return await SaveAsync(encounter, "Tiếp đón", ct);
    }

    public Task<Guid> HandleAsync(RecordVitals r, CancellationToken ct)
    {
        var i = r.Input;
        var vitals = VitalSigns.Create(i.Temperature, i.Pulse, i.Systolic, i.Diastolic, i.RespiratoryRate, i.SpO2, i.HeightCm, i.WeightKg);
        return ChangeAsync(r.Id, "Ghi sinh hiệu", e => e.RecordVitals(vitals), ct);
    }

    public Task<Guid> HandleAsync(StartEncounter r, CancellationToken ct) =>
        ChangeAsync(r.Id, "Bắt đầu khám", e => e.Start(user.FullName), ct);

    public async Task<Guid> HandleAsync(RecordExamination r, CancellationToken ct)
    {
        List<(string, string, bool)> diagnoses = [];
        foreach (var d in r.Input.Diagnoses ?? [])
        {
            var icd = await catalogs.IcdAsync(d.IcdCode, ct);
            diagnoses.Add((icd.Code, icd.Name, d.IsPrimary));
        }
        return await ChangeAsync(r.Id, "Ghi khám bệnh", e =>
        {
            e.RecordExamination(r.Input.History, r.Input.PhysicalExam, r.Input.TreatmentPlan);
            e.SetDiagnoses(diagnoses);
        }, ct);
    }

    public async Task<Guid> HandleAsync(SignEncounter r, CancellationToken ct)
    {
        var o = await orders.ByEncounterAsync(r.Id, ct);
        var p = await prescriptions.ByEncounterAsync(r.Id, ct);
        return await ChangeAsync(r.Id, "Ký bệnh án", e => e.Sign(user.FullName, o, p), ct);
    }

    public Task<Guid> HandleAsync(AddAddendum r, CancellationToken ct) =>
        ChangeAsync(r.Id, "Ghi bổ sung sau ký", e => e.AddAddendum(r.Content, user.FullName), ct);

    public async Task<Guid> HandleAsync(CancelEncounter r, CancellationToken ct)
    {
        var o = await orders.ByEncounterAsync(r.Id, ct);
        var p = await prescriptions.ByEncounterAsync(r.Id, ct);
        return await ChangeAsync(r.Id, "Hủy lượt khám", e => e.Cancel(o, p), ct);
    }

    public async Task<EncounterDetailDto> HandleAsync(GetEncounter r, CancellationToken ct)
    {
        var e = await encounters.GetAsync(r.Id, "lượt khám", ct);
        var patient = await patients.GetAsync(e.PatientId, "người bệnh", ct);
        var o = await orders.ByEncounterAsync(e.Id, ct);
        var p = await prescriptions.ByEncounterAsync(e.Id, ct);
        var department = await catalogs.DepartmentAsync(e.DepartmentCode, ct);
        audit.Record("Xem bệnh án", e.Id);
        await uow.CommitAsync(ct);

        return new EncounterDetailDto(e.Id, e.Code, PatientDto.From(patient), e.DepartmentCode, department.Name, e.Reason, e.IsEmergency,
            e.CoveragePercent, e.InsuranceNumber, e.Status, e.RegisteredAt, e.DoctorName,
            e.Vitals is { } v ? new(v.Temperature, v.Pulse, v.Systolic, v.Diastolic, v.RespiratoryRate, v.SpO2, v.HeightCm, v.WeightKg, v.Bmi) : null,
            e.History, e.PhysicalExam, e.TreatmentPlan,
            e.Diagnoses.OrderByDescending(d => d.IsPrimary).ThenBy(d => d.IcdCode).Select(d => new DiagnosisDto(d.IcdCode, d.Name, d.IsPrimary)).ToList(),
            o.Select(x => new ServiceOrderDto(x.Id, x.ServiceCode, x.ServiceName, x.Category, x.Quantity, x.Status, x.RequiresPrepayment,
                x.OrderedBy, x.OrderedAt, x.Result, x.Conclusion, x.PerformedBy, x.PerformedAt)).ToList(),
            p.Select(x => new PrescriptionDto(x.Id, x.Code, x.DoctorName, x.Status, x.CancelReason, x.Advice, x.AllergyOverrideReason, x.IssuedAt,
                x.Items.Select(i => new PrescriptionItemDto(i.DrugCode, i.DrugName, i.Unit, i.Quantity, i.Dosage)).ToList())).ToList(),
            e.SignedBy, e.SignedAt, e.ContentHash, e.VerifySignature(o, p),
            e.Addenda.OrderBy(a => a.CreatedAt).Select(a => new AddendumDto(a.Content, a.Author, a.CreatedAt)).ToList());
    }

    private async Task<Guid> ChangeAsync(Guid id, string action, Action<Encounter> change, CancellationToken ct)
    {
        var encounter = await encounters.GetAsync(id, "lượt khám", ct);
        change(encounter);
        return await SaveAsync(encounter, action, ct);
    }

    private async Task<Guid> SaveAsync(Encounter encounter, string action, CancellationToken ct)
    {
        audit.Record(action, encounter.Id);
        await uow.CommitAsync(ct);
        return encounter.Id;
    }
}

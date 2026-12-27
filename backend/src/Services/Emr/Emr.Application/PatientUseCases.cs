using Emr.Domain;
using His.Application;

namespace Emr.Application;

public sealed record InsuranceInput(string? Number, DateOnly ValidFrom, DateOnly ValidTo);

public sealed record PatientInput(string? FullName, DateOnly DateOfBirth, Gender Gender, string? CitizenId, string? Phone,
    string? Address, IReadOnlyList<string>? Allergies, InsuranceInput? Insurance)
{
    internal PatientProfile Profile => new(FullName, DateOfBirth, Gender, CitizenId, Phone, Address, Allergies);
    internal InsuranceCard? Card => Insurance is { } i ? InsuranceCard.Create(i.Number, i.ValidFrom, i.ValidTo) : null;
}

public sealed record CreatePatient(PatientInput Input) : IRequest<Guid>;
public sealed record UpdatePatient(Guid Id, PatientInput Input) : IRequest<Guid>;
public sealed record GetPatient(Guid Id) : IRequest<PatientDto>;

internal sealed class PatientHandlers(IPatientRepository patients, ICodeGenerator codes, IAccessAudit audit, IUnitOfWork uow) :
    IRequestHandler<CreatePatient, Guid>, IRequestHandler<UpdatePatient, Guid>, IRequestHandler<GetPatient, PatientDto>
{
    public async Task<Guid> HandleAsync(CreatePatient r, CancellationToken ct)
    {
        var card = r.Input.Card;
        var patient = Patient.Create(await codes.NextAsync("BN", ct), r.Input.Profile, card);
        patients.Add(patient);
        audit.Record("Tạo hồ sơ người bệnh", patient.Id);
        await uow.CommitAsync(ct);
        return patient.Id;
    }

    public async Task<Guid> HandleAsync(UpdatePatient r, CancellationToken ct)
    {
        var patient = await patients.GetAsync(r.Id, "người bệnh", ct);
        patient.Update(r.Input.Profile, r.Input.Card);
        audit.Record("Sửa hồ sơ người bệnh", patient.Id);
        await uow.CommitAsync(ct);
        return patient.Id;
    }

    public async Task<PatientDto> HandleAsync(GetPatient r, CancellationToken ct) =>
        PatientDto.From(await patients.GetAsync(r.Id, "người bệnh", ct));
}

using Emr.Domain;

namespace Emr.Application;

public sealed record InsuranceDto(string Number, DateOnly ValidFrom, DateOnly ValidTo, int CoveragePercent);

public sealed record PatientDto(Guid Id, string Code, string FullName, DateOnly DateOfBirth, Gender Gender, string? CitizenId,
    string? Phone, string? Address, IReadOnlyList<string> Allergies, InsuranceDto? Insurance)
{
    public static PatientDto From(Patient p) => new(p.Id, p.Code, p.FullName, p.DateOfBirth, p.Gender, p.CitizenId, p.Phone,
        p.Address, p.Allergies, p.Insurance is { } i ? new(i.Number, i.ValidFrom, i.ValidTo, i.CoveragePercent) : null);
}

/// <param name="Date">Ngày theo giờ Việt Nam.</param>
public sealed record EncounterFilter(EncounterStatus? Status, DateOnly? Date, string? DepartmentCode, Guid? PatientId, string? Search);

public sealed record EncounterSummaryDto(Guid Id, string Code, Guid PatientId, string PatientCode, string PatientName,
    DateOnly DateOfBirth, Gender Gender, string DepartmentName, string Reason, bool IsEmergency, int CoveragePercent,
    EncounterStatus Status, DateTime RegisteredAt, string? DoctorName, string? PrimaryDiagnosis);

public sealed record VitalsDto(decimal? Temperature, int? Pulse, int? Systolic, int? Diastolic, int? RespiratoryRate, int? SpO2,
    decimal? HeightCm, decimal? WeightKg, decimal? Bmi);

public sealed record DiagnosisDto(string IcdCode, string Name, bool IsPrimary);
public sealed record AddendumDto(string Content, string Author, DateTime CreatedAt);

public sealed record ServiceOrderDto(Guid Id, string ServiceCode, string ServiceName, ServiceCategory Category, int Quantity,
    ServiceOrderStatus Status, bool RequiresPrepayment, string OrderedBy, DateTime OrderedAt, string? Result, string? Conclusion,
    string? PerformedBy, DateTime? PerformedAt);

public sealed record PrescriptionItemDto(string DrugCode, string DrugName, string Unit, int Quantity, string Dosage);

public sealed record PrescriptionDto(Guid Id, string Code, string DoctorName, PrescriptionStatus Status, string? CancelReason,
    string? Advice, string? AllergyOverrideReason, DateTime IssuedAt, IReadOnlyList<PrescriptionItemDto> Items);

public sealed record EncounterDetailDto(Guid Id, string Code, PatientDto Patient, string DepartmentCode, string DepartmentName,
    string Reason, bool IsEmergency, int CoveragePercent, string? InsuranceNumber, EncounterStatus Status, DateTime RegisteredAt,
    string? DoctorName, VitalsDto? Vitals, string? History, string? PhysicalExam, string? TreatmentPlan,
    IReadOnlyList<DiagnosisDto> Diagnoses, IReadOnlyList<ServiceOrderDto> Orders, IReadOnlyList<PrescriptionDto> Prescriptions,
    string? SignedBy, DateTime? SignedAt, string? ContentHash, bool? SignatureValid, IReadOnlyList<AddendumDto> Addenda);

public sealed record WorklistItemDto(Guid Id, Guid EncounterId, string EncounterCode, string PatientCode, string PatientName,
    string ServiceCode, string ServiceName, ServiceCategory Category, int Quantity, ServiceOrderStatus Status,
    bool RequiresPrepayment, string OrderedBy, DateTime OrderedAt, string? Result, string? Conclusion);

public sealed record DepartmentDto(string Code, string Name);
public sealed record ServiceDto(string Code, string Name, ServiceCategory Category);
public sealed record CatalogsDto(IReadOnlyList<DepartmentDto> Departments, IReadOnlyList<ServiceDto> Services);
public sealed record IcdDto(string Code, string Name);
public sealed record DrugDto(string Code, string Name, string ActiveIngredient, string Unit);
public sealed record AccessLogDto(string UserName, string FullName, string Action, DateTime At);

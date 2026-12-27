using Emr.Domain;
using His.Application;

namespace Emr.Application;

public interface IPatientRepository : IRepository<Patient>;

public interface IEncounterRepository : IRepository<Encounter>;

public interface IServiceOrderRepository : IRepository<ServiceOrder>
{
    Task<IReadOnlyList<ServiceOrder>> ByEncounterAsync(Guid encounterId, CancellationToken ct);
}

public interface IPrescriptionRepository : IRepository<Prescription>
{
    Task<IReadOnlyList<Prescription>> ByEncounterAsync(Guid encounterId, CancellationToken ct);
}

public interface ICatalogRepository
{
    Task<Department> DepartmentAsync(string? code, CancellationToken ct);
    Task<MedicalService> ServiceAsync(string? code, CancellationToken ct);
    Task<IcdCode> IcdAsync(string? code, CancellationToken ct);
    Task<DrugReference?> DrugAsync(string code, CancellationToken ct);
    void AddDrug(DrugReference drug);
}

public sealed record HoldLine(string DrugCode, int Quantity, string Dosage);
public sealed record StockHold(Guid PrescriptionId, string PrescriptionCode, Guid EncounterId, string EncounterCode,
    string PatientName, string DoctorName, IReadOnlyList<HoldLine> Items);

/// <summary>Kho dược (service PHA). Gọi đồng bộ vì bác sĩ phải biết ngay thuốc còn hay hết.</summary>
public interface IPharmacyStock
{
    /// <summary>Giữ tạm đủ mọi thuốc, hoặc ném DomainException nêu thuốc thiếu, hoặc ServiceUnavailableException nếu không hỏi được PHA.</summary>
    Task HoldAsync(StockHold hold, CancellationToken ct);

    /// <summary>Trả thuốc đã giữ. Không ném lỗi: nếu không gọi được thì PHA tự trả khi hết hạn giữ.</summary>
    Task ReleaseAsync(Guid prescriptionId);
}

/// <summary>Ghi nhật ký truy cập, lưu cùng Unit of Work.</summary>
public interface IAccessAudit
{
    void Record(string action, Guid subjectId);
}

/// <summary>Phía đọc: truy vấn thẳng ra DTO, không đi qua aggregate.</summary>
public interface IEmrQueries
{
    Task<IReadOnlyList<PatientDto>> SearchPatientsAsync(string? search, CancellationToken ct);
    Task<IReadOnlyList<EncounterSummaryDto>> EncountersAsync(EncounterFilter filter, CancellationToken ct);
    Task<IReadOnlyList<WorklistItemDto>> WorklistAsync(ServiceOrderStatus? status, CancellationToken ct);
    Task<CatalogsDto> CatalogsAsync(CancellationToken ct);
    Task<IReadOnlyList<IcdDto>> SearchIcdAsync(string? search, CancellationToken ct);
    Task<IReadOnlyList<DrugDto>> SearchDrugsAsync(string? search, CancellationToken ct);
    Task<IReadOnlyList<AccessLogDto>> AccessLogAsync(Guid subjectId, CancellationToken ct);
}

namespace His.Contracts;

/// <summary>
/// Hợp đồng dữ liệu giữa các service. Chỉ được thêm trường mới có giá trị mặc định;
/// không đổi tên hay xóa trường, vì bên nhận có thể đang chạy phiên bản cũ.
/// </summary>
public abstract record IntegrationEvent
{
    public Guid EventId { get; init; } = Guid.CreateVersion7();
    public DateTime OccurredAt { get; init; } = DateTime.UtcNow;
}

// ---- EMR phát ----
public sealed record EncounterRegistered(
    Guid EncounterId, string EncounterCode, string PatientCode, string PatientName,
    int CoveragePercent, string? InsuranceNumber, string ExamServiceCode) : IntegrationEvent;

public sealed record EncounterCancelled(Guid EncounterId) : IntegrationEvent;

public sealed record ServiceOrdered(
    Guid OrderId, Guid EncounterId, string ServiceCode, string ServiceName, int Quantity) : IntegrationEvent;

public sealed record ServiceOrderCancelled(Guid OrderId, Guid EncounterId) : IntegrationEvent;

public sealed record PrescribedDrug(string DrugCode, int Quantity, string Dosage);

public sealed record PrescriptionIssued(
    Guid PrescriptionId, string PrescriptionCode, Guid EncounterId, string EncounterCode,
    string PatientName, string DoctorName, IReadOnlyList<PrescribedDrug> Items) : IntegrationEvent;

// ---- PHA phát ----
public sealed record DrugCatalogChanged(
    string Code, string Name, string ActiveIngredient, string Unit, bool IsActive) : IntegrationEvent;

public sealed record PricedDrug(
    string DrugCode, string DrugName, string Unit, int Quantity, decimal UnitPrice, bool InsuranceCovered);

public sealed record DispenseOrderPriced(
    Guid PrescriptionId, Guid EncounterId, IReadOnlyList<PricedDrug> Items) : IntegrationEvent;

/// <param name="WasPriced">false nếu phiếu bị hủy khi chưa giữ được hàng, nghĩa là PAY chưa từng nhận tiền thuốc.</param>
public sealed record DispenseOrderCancelled(
    Guid PrescriptionId, Guid EncounterId, string Reason, bool WasPriced) : IntegrationEvent;

public sealed record PrescriptionDispensed(Guid PrescriptionId, string DispensedBy) : IntegrationEvent;

// ---- PAY phát ----
public sealed record ChargesSettled(
    Guid EncounterId, IReadOnlyList<Guid> ServiceOrderIds, IReadOnlyList<Guid> PrescriptionIds) : IntegrationEvent;

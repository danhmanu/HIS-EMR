using His.SharedKernel;

namespace Emr.Domain;

public enum ServiceOrderStatus { Ordered, Paid, Completed, Cancelled }

public sealed record ServiceOrderedEvent(ServiceOrder Order) : IDomainEvent;
public sealed record ServiceOrderCancelledEvent(ServiceOrder Order) : IDomainEvent;

/// <summary>
/// Chỉ định cận lâm sàng/thủ thuật. Là aggregate riêng vì trạng thái thanh toán đến bất đồng bộ từ PAY;
/// nếu nằm trong Encounter thì sẽ gây xung đột phiên bản với bác sĩ đang ghi bệnh án.
/// </summary>
public sealed class ServiceOrder : AggregateRoot
{
    public Guid EncounterId { get; private set; }
    public string ServiceCode { get; private set; } = "";
    public string ServiceName { get; private set; } = "";
    public ServiceCategory Category { get; private set; }
    public int Quantity { get; private set; }
    public bool RequiresPrepayment { get; private set; }
    public ServiceOrderStatus Status { get; private set; }
    public string OrderedBy { get; private set; } = "";
    public DateTime OrderedAt { get; private set; }
    public string? Result { get; private set; }
    public string? Conclusion { get; private set; }
    public string? PerformedBy { get; private set; }
    public DateTime? PerformedAt { get; private set; }

    public bool IsClosed => Status is ServiceOrderStatus.Completed or ServiceOrderStatus.Cancelled;

    private ServiceOrder() { }

    public static ServiceOrder Create(Encounter encounter, MedicalService service, int quantity, string orderedBy)
    {
        Guard.Against(service.Category == ServiceCategory.Exam, "Công khám được tính khi tiếp đón, không chỉ định thêm.");
        encounter.AuthorizeNewOrder();
        var o = new ServiceOrder
        {
            EncounterId = encounter.Id,
            ServiceCode = service.Code,
            ServiceName = service.Name,
            Category = service.Category,
            Quantity = Guard.Positive(quantity, "Số lượng"),
            RequiresPrepayment = !encounter.IsEmergency,
            Status = ServiceOrderStatus.Ordered,
            OrderedBy = orderedBy,
            OrderedAt = DateTime.UtcNow,
        };
        o.Raise(new ServiceOrderedEvent(o));
        return o;
    }

    /// <summary>Bỏ qua nếu đã thực hiện hoặc đã hủy: cấp cứu làm trước trả tiền sau, và PAY tự hoàn tiền khi hủy.</summary>
    public void MarkPaid()
    {
        if (Status != ServiceOrderStatus.Ordered) return;
        Status = ServiceOrderStatus.Paid;
        Touch();
    }

    public void Complete(string? result, string? conclusion, string performedBy)
    {
        Guard.Against(IsClosed, "Chỉ định đã có kết quả hoặc đã hủy.");
        Guard.Against(RequiresPrepayment && Status != ServiceOrderStatus.Paid, "Chỉ định chưa được thanh toán.");
        Result = Guard.Required(result, "Kết quả", 4000);
        Conclusion = Guard.Optional(conclusion, "Kết luận", 2000);
        PerformedBy = performedBy;
        PerformedAt = DateTime.UtcNow;
        Status = ServiceOrderStatus.Completed;
        Touch();
    }

    public void Cancel()
    {
        Guard.Against(IsClosed, "Chỉ định đã có kết quả hoặc đã hủy.");
        Status = ServiceOrderStatus.Cancelled;
        Touch();
        Raise(new ServiceOrderCancelledEvent(this));
    }
}

public enum PrescriptionStatus { Issued, Paid, Dispensed, Cancelled }

public sealed record PrescriptionIssuedEvent(Prescription Prescription, Encounter Encounter, Patient Patient) : IDomainEvent;

public sealed class PrescriptionItem : Entity
{
    public string DrugCode { get; private set; } = "";
    public string DrugName { get; private set; } = "";
    public string Unit { get; private set; } = "";
    public int Quantity { get; private set; }
    public string Dosage { get; private set; } = "";

    private PrescriptionItem() { }

    internal PrescriptionItem(DrugReference drug, int quantity, string? dosage)
    {
        DrugCode = drug.Code;
        DrugName = drug.Name;
        Unit = drug.Unit;
        Quantity = Guard.Positive(quantity, $"Số lượng {drug.Name}");
        Dosage = Guard.Required(dosage, $"Liều dùng {drug.Name}", 300);
    }
}

/// <summary>
/// Đơn thuốc. EMR sở hữu nội dung y khoa; PHA quyết định việc giữ hàng, cấp phát và hủy cấp phát,
/// nên trạng thái ở đây chỉ phản ánh event từ PHA và PAY.
/// </summary>
public sealed class Prescription : AggregateRoot
{
    private readonly List<PrescriptionItem> _items = [];

    public string Code { get; private set; } = "";
    public Guid EncounterId { get; private set; }
    public string DoctorName { get; private set; } = "";
    public string? Advice { get; private set; }
    public string? AllergyOverrideReason { get; private set; }
    public PrescriptionStatus Status { get; private set; }
    public string? CancelReason { get; private set; }
    public DateTime IssuedAt { get; private set; }
    public IReadOnlyList<PrescriptionItem> Items => _items;

    private Prescription() { }

    public static Prescription Issue(string code, Encounter encounter, Patient patient, string doctorName,
        IReadOnlyList<(DrugReference Drug, int Quantity, string? Dosage)> lines, string? advice, string? allergyOverrideReason)
    {
        encounter.AuthorizeNewOrder();
        Guard.Against(lines.Count == 0, "Đơn thuốc chưa có thuốc nào.");
        Guard.Against(!encounter.Diagnoses.Any(), "Phải có chẩn đoán trước khi kê đơn.");
        Guard.Against(lines.DistinctBy(l => l.Drug.Code).Count() != lines.Count, "Đơn thuốc bị trùng thuốc.");

        var overrideReason = Guard.Optional(allergyOverrideReason, "Lý do vẫn kê thuốc dị ứng", 500);
        var warnings = lines.Select(l => (l.Drug, Allergy: patient.FindAllergyTo(l.Drug.ActiveIngredient)))
            .Where(x => x.Allergy is not null).Select(x => $"{x.Drug.Name} (dị ứng: {x.Allergy})").ToList();
        Guard.Against(warnings.Count > 0 && overrideReason is null,
            $"Người bệnh có tiền sử dị ứng với {string.Join(", ", warnings)}. Đổi thuốc hoặc ghi rõ lý do vẫn kê.");

        var p = new Prescription
        {
            Code = code,
            EncounterId = encounter.Id,
            DoctorName = doctorName,
            Advice = Guard.Optional(advice, "Lời dặn", 1000),
            AllergyOverrideReason = warnings.Count > 0 ? overrideReason : null,
            Status = PrescriptionStatus.Issued,
            IssuedAt = DateTime.UtcNow,
        };
        p._items.AddRange(lines.Select(l => new PrescriptionItem(l.Drug, l.Quantity, l.Dosage)));
        p.Raise(new PrescriptionIssuedEvent(p, encounter, patient));
        return p;
    }

    public void MarkPaid()
    {
        if (Status != PrescriptionStatus.Issued) return;
        Status = PrescriptionStatus.Paid;
        Touch();
    }

    public void MarkDispensed()
    {
        Status = PrescriptionStatus.Dispensed;
        Touch();
    }

    public void MarkCancelled(string reason)
    {
        if (Status == PrescriptionStatus.Dispensed) return;
        Status = PrescriptionStatus.Cancelled;
        CancelReason = reason;
        Touch();
    }
}

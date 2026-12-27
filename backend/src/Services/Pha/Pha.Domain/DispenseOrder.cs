using His.SharedKernel;

namespace Pha.Domain;

/// <summary>Held: giữ tạm trong lúc EMR lưu đơn, chưa phải phiếu thật và không hiện cho dược sĩ.</summary>
public enum DispenseStatus { Held, OutOfStock, AwaitingPayment, ReadyToDispense, Dispensed, Cancelled }

public sealed record DispenseOrderPricedEvent(DispenseOrder Order) : IDomainEvent;
public sealed record DispenseOrderCancelledEvent(DispenseOrder Order, bool WasPriced) : IDomainEvent;
public sealed record DispensedEvent(DispenseOrder Order) : IDomainEvent;

public sealed class DispenseLine : Entity
{
    public Guid DrugId { get; private set; }
    public string DrugCode { get; private set; } = "";
    public string DrugName { get; private set; } = "";
    public string Unit { get; private set; } = "";
    public int Quantity { get; private set; }
    public string Dosage { get; private set; } = "";
    /// <summary>Giá chốt tại thời điểm giữ hàng; đổi giá danh mục sau đó không ảnh hưởng phiếu này.</summary>
    public decimal UnitPrice { get; internal set; }
    public bool InsuranceCovered { get; internal set; }
    public List<BatchReservation> Reservations { get; internal set; } = [];

    private DispenseLine() { }
    internal DispenseLine(Drug drug, int quantity, string dosage) =>
        (DrugId, DrugCode, DrugName, Unit, Quantity, Dosage) = (drug.Id, drug.Code, drug.Name, drug.Unit, quantity, dosage);
}

/// <summary>Phiếu cấp phát, tạo từ một đơn thuốc. Id trùng Id đơn thuốc bên EMR.</summary>
public sealed class DispenseOrder : AggregateRoot
{
    private readonly List<DispenseLine> _lines = [];

    public string PrescriptionCode { get; private set; } = "";
    public Guid EncounterId { get; private set; }
    public string EncounterCode { get; private set; } = "";
    public string PatientName { get; private set; } = "";
    public string DoctorName { get; private set; } = "";
    public DispenseStatus Status { get; private set; }
    public DateTime? HeldUntil { get; private set; }
    public string? CancelReason { get; private set; }
    public string? DispensedBy { get; private set; }
    public DateTime? DispensedAt { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public IReadOnlyList<DispenseLine> Lines => _lines;

    private DispenseOrder() { }

    public static DispenseOrder Create(Guid prescriptionId, string prescriptionCode, Guid encounterId, string encounterCode,
        string patientName, string doctorName, IReadOnlyList<(Drug Drug, int Quantity, string Dosage)> lines)
    {
        var o = new DispenseOrder
        {
            Id = prescriptionId, PrescriptionCode = prescriptionCode, EncounterId = encounterId, EncounterCode = encounterCode,
            PatientName = patientName, DoctorName = doctorName, Status = DispenseStatus.OutOfStock, CreatedAt = DateTime.UtcNow,
        };
        o._lines.AddRange(lines.Select(l => new DispenseLine(l.Drug, l.Quantity, l.Dosage)));
        return o;
    }

    /// <summary>
    /// Giữ hàng cho cả phiếu, hoặc không giữ gì nếu có một thuốc thiếu. Sửa nhiều aggregate Drug
    /// trong một transaction là chủ ý: cùng service, cùng CSDL, và không được phép giữ hàng nửa vời.
    /// </summary>
    public bool TryAllocate(IReadOnlyDictionary<Guid, Drug> drugs, DateOnly today)
    {
        Guard.Against(Status != DispenseStatus.OutOfStock, "Phiếu đã được phân bổ hoặc đã đóng.");
        if (_lines.Any(l => drugs[l.DrugId].AvailableOn(today) < l.Quantity)) return false;
        ReserveAll(drugs, today);
        AwaitPayment();
        return true;
    }

    /// <summary>
    /// Giữ tạm trước khi EMR lưu đơn. Thiếu bất kỳ thuốc nào thì từ chối cả đơn và nêu rõ từng thuốc thiếu.
    /// Nếu EMR không xác nhận trước <paramref name="until"/>, phiếu bị bỏ và thuốc trở lại kho.
    /// </summary>
    public void Hold(IReadOnlyDictionary<Guid, Drug> drugs, DateOnly today, DateTime until)
    {
        Guard.Against(Status != DispenseStatus.OutOfStock, "Phiếu đã được phân bổ hoặc đã đóng.");
        var shortages = _lines.Select(l => (Line: l, Available: drugs[l.DrugId].AvailableOn(today))).Where(x => x.Available < x.Line.Quantity)
            .Select(x => $"{x.Line.DrugName} (cần {x.Line.Quantity}, còn {x.Available} {x.Line.Unit})").ToList();
        Guard.Against(shortages.Count > 0, $"Kho không đủ thuốc: {string.Join("; ", shortages)}. Đơn chưa được lưu, hãy đổi thuốc hoặc giảm số lượng.");
        ReserveAll(drugs, today);
        Status = DispenseStatus.Held;
        HeldUntil = until;
        Touch();
    }

    /// <summary>EMR đã lưu đơn: phiếu giữ tạm thành phiếu thật và báo giá cho PAY.</summary>
    public void Confirm()
    {
        Guard.Against(Status != DispenseStatus.Held, "Phiếu không ở trạng thái giữ tạm.");
        HeldUntil = null;
        AwaitPayment();
    }

    /// <summary>Trả thuốc của phiếu giữ tạm về kho; bên gọi xóa phiếu sau đó.</summary>
    public void Discard(IReadOnlyDictionary<Guid, Drug> drugs)
    {
        Guard.Against(Status != DispenseStatus.Held, "Chỉ bỏ được phiếu giữ tạm.");
        ReleaseAll(drugs);
        Touch();
    }

    private void ReserveAll(IReadOnlyDictionary<Guid, Drug> drugs, DateOnly today)
    {
        foreach (var line in _lines)
        {
            var drug = drugs[line.DrugId];
            line.Reservations = [.. drug.Reserve(line.Quantity, today)];
            line.UnitPrice = drug.UnitPrice;
            line.InsuranceCovered = drug.InsuranceCovered;
        }
    }

    private void AwaitPayment()
    {
        Status = DispenseStatus.AwaitingPayment;
        Touch();
        Raise(new DispenseOrderPricedEvent(this));
    }

    /// <summary>Bỏ qua nếu đã hủy: PAY tự hoàn tiền khi nhận DispenseOrderCancelled.</summary>
    public void MarkPaid()
    {
        if (Status != DispenseStatus.AwaitingPayment) return;
        Status = DispenseStatus.ReadyToDispense;
        Touch();
    }

    public void Dispense(IReadOnlyDictionary<Guid, Drug> drugs, string pharmacist, DateOnly today)
    {
        Guard.Against(Status != DispenseStatus.ReadyToDispense, Status == DispenseStatus.AwaitingPayment
            ? "Đơn thuốc chưa được thanh toán." : "Phiếu không ở trạng thái chờ cấp phát.");
        foreach (var line in _lines)
            foreach (var r in line.Reservations)
                drugs[line.DrugId].Dispense(r.BatchId, r.Quantity, today, PrescriptionCode);
        Status = DispenseStatus.Dispensed;
        DispensedBy = pharmacist;
        DispensedAt = DateTime.UtcNow;
        Touch();
        Raise(new DispensedEvent(this));
    }

    /// <summary>Thay lô đã hết hạn trong lúc chờ. Giá đã chốt giữ nguyên.</summary>
    public void Reallocate(IReadOnlyDictionary<Guid, Drug> drugs, DateOnly today)
    {
        Guard.Against(Status is not (DispenseStatus.AwaitingPayment or DispenseStatus.ReadyToDispense), "Phiếu không còn giữ hàng để phân bổ lại.");
        ReleaseAll(drugs);
        foreach (var line in _lines) line.Reservations = [.. drugs[line.DrugId].Reserve(line.Quantity, today)];
        Touch();
    }

    public void Cancel(IReadOnlyDictionary<Guid, Drug> drugs, string? reason)
    {
        Guard.Against(Status is DispenseStatus.Held or DispenseStatus.Dispensed or DispenseStatus.Cancelled, "Phiếu chưa xác nhận, đã cấp phát hoặc đã hủy.");
        CancelReason = Guard.Required(reason, "Lý do hủy", 300);
        var wasPriced = Status != DispenseStatus.OutOfStock;
        ReleaseAll(drugs);
        Status = DispenseStatus.Cancelled;
        Touch();
        Raise(new DispenseOrderCancelledEvent(this, wasPriced));
    }

    private void ReleaseAll(IReadOnlyDictionary<Guid, Drug> drugs)
    {
        foreach (var line in _lines)
        {
            foreach (var r in line.Reservations) drugs[line.DrugId].Release(r.BatchId, r.Quantity);
            line.Reservations = [];
        }
    }
}

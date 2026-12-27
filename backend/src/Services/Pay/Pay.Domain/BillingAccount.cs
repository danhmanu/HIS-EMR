using His.SharedKernel;

namespace Pay.Domain;

public enum ChargeType { Exam, Service, Drug }
public enum ChargeStatus { Pending, Paid, Voided, RefundDue, Refunded }
public enum PaymentMethod { Cash, Card, Transfer }
public enum PaymentKind { Payment, Refund }

public sealed record ChargesSettledEvent(Guid EncounterId, IReadOnlyList<ChargeLine> Lines) : IDomainEvent;

public sealed class ChargeLine : Entity
{
    public ChargeType Type { get; private set; }
    /// <summary>Đối tượng phát sinh phí: lượt khám, chỉ định hoặc đơn thuốc.</summary>
    public Guid SourceId { get; private set; }
    public string Code { get; private set; } = "";
    public string Name { get; private set; } = "";
    public int Quantity { get; private set; }
    public decimal UnitPrice { get; private set; }
    public int CoveragePercent { get; private set; }
    public decimal Amount { get; private set; }
    public decimal InsuranceAmount { get; private set; }
    public decimal PatientAmount { get; private set; }
    public ChargeStatus Status { get; internal set; }
    public Guid? PaymentId { get; internal set; }
    public DateTime CreatedAt { get; private set; }

    private ChargeLine() { }

    internal ChargeLine(ChargeType type, Guid sourceId, string code, string name, int quantity, decimal unitPrice, int coveragePercent)
    {
        (Type, SourceId, Code, Name) = (type, sourceId, code, name);
        Quantity = Guard.Positive(quantity, "Số lượng");
        Guard.Against(unitPrice <= 0, $"{name} chưa có đơn giá.");
        UnitPrice = unitPrice;
        CoveragePercent = coveragePercent;
        Amount = unitPrice * quantity;
        // Làm tròn tới đồng ở phần BHYT; phần người bệnh là số còn lại nên tổng luôn khớp.
        InsuranceAmount = Math.Round(Amount * coveragePercent / 100, 0, MidpointRounding.AwayFromZero);
        PatientAmount = Amount - InsuranceAmount;
        CreatedAt = DateTime.UtcNow;
    }
}

/// <summary>Biên lai thu hoặc phiếu chi hoàn tiền; không bao giờ sửa sau khi lập.</summary>
public sealed class Payment : Entity
{
    public string Code { get; private set; } = "";
    public PaymentKind Kind { get; private set; }
    public PaymentMethod Method { get; private set; }
    public decimal Amount { get; private set; }
    public string CashierName { get; private set; } = "";
    public DateTime CreatedAt { get; private set; }

    private Payment() { }
    internal Payment(string code, PaymentKind kind, PaymentMethod method, decimal amount, string cashier) =>
        (Code, Kind, Method, Amount, CashierName, CreatedAt) = (code, kind, method, amount, cashier, DateTime.UtcNow);
}

/// <summary>Hồ sơ viện phí của một lượt khám. Id trùng Id lượt khám bên EMR.</summary>
public sealed class BillingAccount : AggregateRoot
{
    private readonly List<ChargeLine> _lines = [];
    private readonly List<Payment> _payments = [];

    public string EncounterCode { get; private set; } = "";
    public string PatientCode { get; private set; } = "";
    public string PatientName { get; private set; } = "";
    public int CoveragePercent { get; private set; }
    public string? InsuranceNumber { get; private set; }
    public DateTime OpenedAt { get; private set; }
    public IReadOnlyList<ChargeLine> Lines => _lines;
    public IReadOnlyList<Payment> Payments => _payments;

    private BillingAccount() { }

    public static BillingAccount Open(Guid encounterId, string encounterCode, string patientCode, string patientName, int coveragePercent, string? insuranceNumber)
    {
        Guard.Against(coveragePercent is < 0 or > 100, "Mức hưởng BHYT không hợp lệ.");
        return new BillingAccount
        {
            Id = encounterId, EncounterCode = encounterCode, PatientCode = patientCode, PatientName = patientName,
            CoveragePercent = coveragePercent, InsuranceNumber = insuranceNumber, OpenedAt = DateTime.UtcNow,
        };
    }

    public void AddCharge(ChargeType type, Guid sourceId, string code, string name, int quantity, decimal unitPrice, bool insuranceCovered)
    {
        _lines.Add(new ChargeLine(type, sourceId, code, name, quantity, unitPrice, insuranceCovered ? CoveragePercent : 0));
        Touch();
    }

    /// <summary>Hủy phí của một nguồn: chưa thu thì bỏ, đã thu thì chuyển sang chờ hoàn tiền.</summary>
    public void VoidCharges(Guid sourceId)
    {
        var lines = _lines.Where(l => l.SourceId == sourceId).ToList();
        // Event tạo phí có thể chưa tới; ném lỗi để event hủy được gửi lại sau.
        if (lines.Count == 0) throw new NotFoundException("khoản phí cần hủy");
        foreach (var line in lines)
            line.Status = line.Status switch
            {
                ChargeStatus.Pending => ChargeStatus.Voided,
                ChargeStatus.Paid => line.PatientAmount > 0 ? ChargeStatus.RefundDue : ChargeStatus.Refunded,
                var s => s,
            };
        Touch();
    }

    /// <param name="expectedAmount">Số tiền thu ngân nhìn thấy; chặn việc thu sai khi có phí mới phát sinh trong lúc đó.</param>
    public Payment Pay(string code, PaymentMethod method, decimal expectedAmount, string cashier) =>
        Settle(ChargeStatus.Pending, ChargeStatus.Paid, PaymentKind.Payment, code, method, expectedAmount, cashier, "Không còn khoản nào cần thu.");

    public Payment Refund(string code, PaymentMethod method, decimal expectedAmount, string cashier) =>
        Settle(ChargeStatus.RefundDue, ChargeStatus.Refunded, PaymentKind.Refund, code, method, expectedAmount, cashier, "Không có khoản nào cần hoàn.");

    private Payment Settle(ChargeStatus from, ChargeStatus to, PaymentKind kind, string code, PaymentMethod method,
        decimal expectedAmount, string cashier, string nothingToDo)
    {
        var lines = _lines.Where(l => l.Status == from).ToList();
        Guard.Against(lines.Count == 0, nothingToDo);
        var amount = lines.Sum(l => l.PatientAmount);
        Guard.Against(amount != expectedAmount, $"Số tiền đã thay đổi thành {amount:N0} đ. Hãy tải lại hồ sơ viện phí.");
        var payment = new Payment(code, kind, method, amount, cashier);
        _payments.Add(payment);
        foreach (var line in lines)
        {
            line.Status = to;
            if (kind == PaymentKind.Payment) line.PaymentId = payment.Id;
        }
        Touch();
        if (kind == PaymentKind.Payment) Raise(new ChargesSettledEvent(Id, lines));
        return payment;
    }
}

/// <summary>Bảng giá dịch vụ kỹ thuật. Giá thuốc do PHA quyết định.</summary>
public sealed class ServicePrice
{
    public string Code { get; private set; } = "";
    public string Name { get; private set; } = "";
    public decimal UnitPrice { get; private set; }
    public bool InsuranceCovered { get; private set; }

    private ServicePrice() { }
    public ServicePrice(string? code, string? name, decimal unitPrice, bool insuranceCovered)
    {
        Code = Guard.Required(code, "Mã dịch vụ", 30);
        Change(name, unitPrice, insuranceCovered);
    }

    /// <summary>Chỉ áp dụng cho phí phát sinh sau đó; phí đã ghi giữ giá cũ.</summary>
    public void Change(string? name, decimal unitPrice, bool insuranceCovered)
    {
        Guard.Against(unitPrice <= 0 || unitPrice != decimal.Truncate(unitPrice), "Đơn giá phải là số nguyên đồng lớn hơn 0.");
        (Name, UnitPrice, InsuranceCovered) = (Guard.Required(name, "Tên dịch vụ"), unitPrice, insuranceCovered);
    }
}

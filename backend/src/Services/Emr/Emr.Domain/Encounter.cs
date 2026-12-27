using System.Security.Cryptography;
using System.Text.Json;
using His.SharedKernel;

namespace Emr.Domain;

public enum EncounterStatus { Registered, InProgress, Signed, Cancelled }

public sealed record EncounterRegisteredEvent(Encounter Encounter, Patient Patient) : IDomainEvent;
public sealed record EncounterCancelledEvent(Guid EncounterId) : IDomainEvent;

public sealed record VitalSigns
{
    public decimal? Temperature { get; private init; }
    public int? Pulse { get; private init; }
    public int? Systolic { get; private init; }
    public int? Diastolic { get; private init; }
    public int? RespiratoryRate { get; private init; }
    public int? SpO2 { get; private init; }
    public decimal? HeightCm { get; private init; }
    public decimal? WeightKg { get; private init; }

    private VitalSigns() { }

    public static VitalSigns Create(decimal? temperature, int? pulse, int? systolic, int? diastolic,
        int? respiratoryRate, int? spO2, decimal? heightCm, decimal? weightKg)
    {
        Guard.Against(temperature is null && pulse is null && systolic is null && diastolic is null && respiratoryRate is null
            && spO2 is null && heightCm is null && weightKg is null, "Chưa nhập chỉ số sinh hiệu nào.");
        // Chặn lỗi gõ nhầm, không phải ngưỡng bình thường/bất thường trên lâm sàng.
        InRange(temperature, 30, 45, "Nhiệt độ");
        InRange(pulse, 20, 300, "Mạch");
        InRange(systolic, 40, 300, "Huyết áp tâm thu");
        InRange(diastolic, 20, 200, "Huyết áp tâm trương");
        InRange(respiratoryRate, 5, 100, "Nhịp thở");
        InRange(spO2, 30, 100, "SpO2");
        InRange(heightCm, 20, 250, "Chiều cao");
        InRange(weightKg, 0.3m, 400, "Cân nặng");
        Guard.Against(systolic.HasValue != diastolic.HasValue, "Huyết áp phải nhập đủ tâm thu và tâm trương.");
        Guard.Against(systolic <= diastolic, "Huyết áp tâm thu phải lớn hơn tâm trương.");
        return new VitalSigns
        {
            Temperature = temperature, Pulse = pulse, Systolic = systolic, Diastolic = diastolic,
            RespiratoryRate = respiratoryRate, SpO2 = spO2, HeightCm = heightCm, WeightKg = weightKg,
        };
    }

    public decimal? Bmi => HeightCm is { } h && WeightKg is { } w ? Math.Round(w / (h / 100 * (h / 100)), 1) : null;

    private static void InRange(decimal? value, decimal min, decimal max, string field) =>
        Guard.Against(value < min || value > max, $"{field} phải trong khoảng {min} - {max}.");
}

public sealed class Diagnosis : Entity
{
    public string IcdCode { get; private set; } = "";
    public string Name { get; private set; } = "";
    public bool IsPrimary { get; private set; }

    private Diagnosis() { }
    internal Diagnosis(string icdCode, string name, bool isPrimary) => (IcdCode, Name, IsPrimary) = (icdCode, name, isPrimary);
}

/// <summary>Bổ sung sau khi ký: nội dung đã ký không bao giờ bị sửa.</summary>
public sealed class Addendum : Entity
{
    public string Content { get; private set; } = "";
    public string Author { get; private set; } = "";
    public DateTime CreatedAt { get; private set; }

    private Addendum() { }
    internal Addendum(string content, string author) => (Content, Author, CreatedAt) = (content, author, DateTime.UtcNow);
}

/// <summary>Lượt khám, đồng thời là hồ sơ bệnh án ngoại trú của lượt đó.</summary>
public sealed class Encounter : AggregateRoot
{
    private readonly List<Diagnosis> _diagnoses = [];
    private readonly List<Addendum> _addenda = [];

    public string Code { get; private set; } = "";
    public Guid PatientId { get; private set; }
    public string DepartmentCode { get; private set; } = "";
    public string ExamServiceCode { get; private set; } = "";
    public string Reason { get; private set; } = "";
    public bool IsEmergency { get; private set; }
    public int CoveragePercent { get; private set; }
    public string? InsuranceNumber { get; private set; }
    public EncounterStatus Status { get; private set; }
    public DateTime RegisteredAt { get; private set; }

    public VitalSigns? Vitals { get; private set; }
    public string? DoctorName { get; private set; }
    public string? History { get; private set; }
    public string? PhysicalExam { get; private set; }
    public string? TreatmentPlan { get; private set; }

    public string? SignedBy { get; private set; }
    public DateTime? SignedAt { get; private set; }
    public string? ContentHash { get; private set; }

    public IReadOnlyList<Diagnosis> Diagnoses => _diagnoses;
    public IReadOnlyList<Addendum> Addenda => _addenda;

    private Encounter() { }

    public static Encounter Register(string code, Patient patient, string departmentCode, string examServiceCode,
        string? reason, bool isEmergency, bool useInsurance)
    {
        var insurance = useInsurance ? patient.Insurance : null;
        Guard.Against(useInsurance && insurance is null, "Người bệnh chưa có thông tin thẻ BHYT.");
        Guard.Against(insurance is not null && !insurance.IsValidOn(DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7))),
            "Thẻ BHYT đã hết hạn hoặc chưa có hiệu lực.");
        var e = new Encounter
        {
            Code = code,
            PatientId = patient.Id,
            DepartmentCode = departmentCode,
            ExamServiceCode = examServiceCode,
            Reason = Guard.Required(reason, "Lý do khám", 500),
            IsEmergency = isEmergency,
            CoveragePercent = insurance?.CoveragePercent ?? 0,
            InsuranceNumber = insurance?.Number,
            Status = EncounterStatus.Registered,
            RegisteredAt = DateTime.UtcNow,
        };
        e.Raise(new EncounterRegisteredEvent(e, patient));
        return e;
    }

    public void RecordVitals(VitalSigns vitals)
    {
        EnsureEditable();
        Vitals = vitals;
        Touch();
    }

    public void Start(string doctorName)
    {
        Guard.Against(Status != EncounterStatus.Registered, "Chỉ bắt đầu khám khi lượt khám đang chờ.");
        Status = EncounterStatus.InProgress;
        DoctorName = doctorName;
        Touch();
    }

    public void RecordExamination(string? history, string? physicalExam, string? treatmentPlan)
    {
        EnsureInProgress();
        History = Guard.Optional(history, "Bệnh sử", 4000);
        PhysicalExam = Guard.Optional(physicalExam, "Khám lâm sàng", 4000);
        TreatmentPlan = Guard.Optional(treatmentPlan, "Hướng điều trị", 4000);
        Touch();
    }

    public void SetDiagnoses(IReadOnlyList<(string Code, string Name, bool IsPrimary)> diagnoses)
    {
        EnsureInProgress();
        Guard.Against(diagnoses.Count > 0 && diagnoses.Count(d => d.IsPrimary) != 1, "Phải có đúng một chẩn đoán chính.");
        Guard.Against(diagnoses.DistinctBy(d => d.Code).Count() != diagnoses.Count, "Chẩn đoán bị trùng mã ICD-10.");
        _diagnoses.Clear();
        _diagnoses.AddRange(diagnoses.Select(d => new Diagnosis(d.Code, d.Name, d.IsPrimary)));
        Touch();
    }

    /// <summary>
    /// Gọi trước khi thêm chỉ định hoặc đơn thuốc. Tăng Version để không thể ký bệnh án
    /// đúng lúc một y lệnh mới đang được thêm vào.
    /// </summary>
    public void AuthorizeNewOrder()
    {
        EnsureInProgress();
        Touch();
    }

    public void Sign(string signer, IReadOnlyList<ServiceOrder> orders, IReadOnlyList<Prescription> prescriptions)
    {
        EnsureInProgress();
        Guard.Against(string.IsNullOrEmpty(PhysicalExam), "Chưa ghi nội dung khám lâm sàng.");
        Guard.Against(!_diagnoses.Any(d => d.IsPrimary), "Chưa có chẩn đoán chính.");
        Guard.Against(orders.Any(o => !o.IsClosed), "Còn chỉ định chưa có kết quả hoặc chưa hủy.");
        Status = EncounterStatus.Signed;
        SignedBy = signer;
        SignedAt = DateTime.UtcNow;
        ContentHash = ComputeHash(orders, prescriptions);
        Touch();
    }

    /// <summary>Nội dung hiện tại có còn khớp với lúc ký không; false nghĩa là dữ liệu bị sửa ngoài hệ thống.</summary>
    public bool? VerifySignature(IReadOnlyList<ServiceOrder> orders, IReadOnlyList<Prescription> prescriptions) =>
        ContentHash is null ? null : ContentHash == ComputeHash(orders, prescriptions);

    public void AddAddendum(string? content, string author)
    {
        Guard.Against(Status != EncounterStatus.Signed, "Chỉ ghi bổ sung cho bệnh án đã ký.");
        _addenda.Add(new Addendum(Guard.Required(content, "Nội dung bổ sung", 4000), author));
        Touch();
    }

    public void Cancel(IReadOnlyList<ServiceOrder> orders, IReadOnlyList<Prescription> prescriptions)
    {
        EnsureEditable();
        Guard.Against(orders.Any(o => o.Status != ServiceOrderStatus.Cancelled) || prescriptions.Any(p => p.Status != PrescriptionStatus.Cancelled),
            "Phải hủy hết chỉ định và đơn thuốc trước khi hủy lượt khám.");
        Status = EncounterStatus.Cancelled;
        Touch();
        Raise(new EncounterCancelledEvent(Id));
    }

    private void EnsureEditable() =>
        Guard.Against(Status is EncounterStatus.Signed or EncounterStatus.Cancelled, "Bệnh án đã ký hoặc đã hủy, không thể sửa.");

    private void EnsureInProgress() =>
        Guard.Against(Status != EncounterStatus.InProgress, Status == EncounterStatus.Registered
            ? "Lượt khám chưa bắt đầu." : "Bệnh án đã ký hoặc đã hủy, không thể sửa.");

    // Không băm trạng thái thanh toán/cấp thuốc vì chúng còn thay đổi hợp lệ sau khi ký.
    // Thời gian lấy tới giây vì CSDL lưu độ chính xác thấp hơn .NET; số thập phân đưa về một dạng.
    private string ComputeHash(IReadOnlyList<ServiceOrder> orders, IReadOnlyList<Prescription> prescriptions)
    {
        static string Time(DateTime? t) => t?.ToString("yyyy-MM-ddTHH:mm:ssZ") ?? "";
        static string Number(decimal? n) => n?.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) ?? "";
        var content = new
        {
            Id, Code, PatientId, Reason, DoctorName, History, PhysicalExam, TreatmentPlan, SignedBy, SignedAt = Time(SignedAt),
            Vitals = Vitals is null ? null : new
            {
                T = Number(Vitals.Temperature), Vitals.Pulse, Vitals.Systolic, Vitals.Diastolic, Vitals.RespiratoryRate, Vitals.SpO2,
                H = Number(Vitals.HeightCm), W = Number(Vitals.WeightKg),
            },
            Diagnoses = _diagnoses.OrderBy(d => d.IcdCode, StringComparer.Ordinal).Select(d => new { d.IcdCode, d.Name, d.IsPrimary }),
            Orders = orders.OrderBy(o => o.Id).Select(o => new
            {
                o.Id, o.ServiceCode, o.ServiceName, o.Quantity, Cancelled = o.Status == ServiceOrderStatus.Cancelled,
                o.Result, o.Conclusion, o.PerformedBy, PerformedAt = Time(o.PerformedAt),
            }),
            Prescriptions = prescriptions.OrderBy(p => p.Id).Select(p => new
            {
                p.Id, p.Code, p.DoctorName, p.Advice, p.AllergyOverrideReason,
                Items = p.Items.OrderBy(i => i.DrugCode, StringComparer.Ordinal).Select(i => new { i.DrugCode, i.DrugName, i.Quantity, i.Dosage }),
            }),
        };
        return Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(content)));
    }
}

using Emr.Domain;
using His.SharedKernel;
using Xunit;

namespace His.UnitTests;

public class EmrTests
{
    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7));
    private static readonly MedicalService Lab = new() { Code = "XN01", Name = "Công thức máu", Category = ServiceCategory.Laboratory };

    private static Patient NewPatient(string card = "GD4797912345678", int validDays = 100, params string[] allergies) => Patient.Create("BN1",
        new PatientProfile("Nguyễn Văn An", new DateOnly(1980, 1, 1), Gender.Male, null, null, null, allergies),
        InsuranceCard.Create(card, Today.AddDays(-300), Today.AddDays(validDays)));

    private static Encounter InProgress(Patient patient, bool emergency = false)
    {
        var e = Encounter.Register("BA1", patient, "NOI", "KB01", "Sốt", emergency, useInsurance: true);
        e.Start("BS A");
        e.RecordExamination("Sốt 2 ngày", "Họng đỏ", null);
        e.SetDiagnoses([("J02.9", "Viêm họng cấp", true)]);
        return e;
    }

    private static DrugReference Drug(string code, string ingredient)
    {
        var d = new DrugReference(code);
        d.Apply(code, ingredient, "Viên", true, DateTime.UtcNow);
        return d;
    }

    [Theory]
    [InlineData("TE1797912345678", 100)]
    [InlineData("CK2797912345678", 100)]
    [InlineData("HT3797912345678", 95)]
    [InlineData("gd4 79 7912345678", 80)]
    [InlineData("QN5977912345678", 100)]
    public void Insurance_coverage_follows_benefit_code(string number, int expected) =>
        Assert.Equal(expected, InsuranceCard.Create(number, Today, Today).CoveragePercent);

    [Theory]
    [InlineData("")]
    [InlineData("GD479791234567")]
    [InlineData("GD6797912345678")]
    [InlineData("1D4797912345678")]
    [InlineData("GD47979123X5678")]
    public void Malformed_insurance_number_is_rejected(string number) =>
        Assert.Throws<DomainException>(() => InsuranceCard.Create(number, Today, Today));

    [Fact]
    public void Expired_insurance_cannot_be_used()
    {
        var p = NewPatient(validDays: -1);
        Assert.Throws<DomainException>(() => Encounter.Register("BA1", p, "NOI", "KB01", "Sốt", false, true));
        Assert.Equal(0, Encounter.Register("BA1", p, "NOI", "KB01", "Sốt", false, false).CoveragePercent);
    }

    [Fact]
    public void Exactly_one_primary_diagnosis_is_required()
    {
        var e = InProgress(NewPatient());
        Assert.Throws<DomainException>(() => e.SetDiagnoses([("J00", "a", false)]));
        Assert.Throws<DomainException>(() => e.SetDiagnoses([("J00", "a", true), ("I10", "b", true)]));
    }

    [Fact]
    public void Prescribing_an_allergen_needs_a_reason()
    {
        var p = NewPatient(allergies: "penicillin");
        var e = InProgress(p);
        var lines = new[] { (Drug("AMOX", "Amoxicillin (nhóm Penicillin)"), 10, (string?)"Ngày 2 viên") };
        var error = Assert.Throws<DomainException>(() => Prescription.Issue("DT1", e, p, "BS A", lines, null, " "));
        Assert.Contains("dị ứng", error.Message);
        Assert.Equal("Đã test âm tính", Prescription.Issue("DT1", e, p, "BS A", lines, null, "Đã test âm tính").AllergyOverrideReason);
    }

    [Fact]
    public void Service_must_be_paid_first_except_in_emergency()
    {
        var normal = ServiceOrder.Create(InProgress(NewPatient()), Lab, 1, "BS A");
        Assert.Throws<DomainException>(() => normal.Complete("ok", null, "KTV"));
        normal.MarkPaid();
        normal.Complete("ok", null, "KTV");

        ServiceOrder.Create(InProgress(NewPatient(), emergency: true), Lab, 1, "BS A").Complete("ok", null, "KTV");
    }

    [Fact]
    public void Signing_waits_for_results_then_locks_the_record()
    {
        var e = InProgress(NewPatient());
        var order = ServiceOrder.Create(e, Lab, 1, "BS A");
        Assert.Throws<DomainException>(() => e.Sign("BS A", [order], []));
        order.MarkPaid();
        order.Complete("Bạch cầu 12", null, "KTV");
        e.Sign("BS A", [order], []);

        Assert.True(e.VerifySignature([order], []));
        Assert.False(e.VerifySignature([], []));
        Assert.Throws<DomainException>(() => e.RecordExamination("sửa", "sửa", null));
        Assert.Throws<DomainException>(() => ServiceOrder.Create(e, Lab, 1, "BS A"));
        e.AddAddendum("Bổ sung", "BS A");
        Assert.True(e.VerifySignature([order], []));
    }

    [Fact]
    public void Dispensing_after_signing_keeps_the_signature_valid()
    {
        var p = NewPatient();
        var e = InProgress(p);
        var rx = Prescription.Issue("DT1", e, p, "BS A", [(Drug("PARA", "Paracetamol"), 10, "Ngày 2 viên")], null, null);
        e.Sign("BS A", [], [rx]);
        rx.MarkPaid();
        rx.MarkDispensed();
        Assert.True(e.VerifySignature([], [rx]));
    }

    [Fact]
    public void Late_catalog_event_does_not_overwrite_newer_data()
    {
        var d = Drug("PARA", "Paracetamol");
        d.Apply("Tên cũ", "x", "Viên", false, DateTime.UtcNow.AddDays(-1));
        Assert.True(d.IsActive);
        Assert.Equal("PARA", d.Name);
    }

    [Fact]
    public void Vitals_reject_typos()
    {
        Assert.Throws<DomainException>(() => VitalSigns.Create(375, null, null, null, null, null, null, null));
        Assert.Throws<DomainException>(() => VitalSigns.Create(37, null, 80, 120, null, null, null, null));
        Assert.Equal(22.5m, VitalSigns.Create(null, null, null, null, null, null, 170, 65).Bmi);
    }
}

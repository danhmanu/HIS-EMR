using His.SharedKernel;
using Pay.Domain;
using Xunit;

namespace His.UnitTests;

public class PayTests
{
    private static BillingAccount Account(int coverage = 80) => BillingAccount.Open(Guid.NewGuid(), "BA1", "BN1", "AN", coverage, null);

    [Theory]
    [InlineData(45_000, 1, 80, 36_000, 9_000)]
    [InlineData(333, 1, 80, 266, 67)]
    [InlineData(1_111, 3, 95, 3_166, 167)]
    [InlineData(45_000, 1, 0, 0, 45_000)]
    [InlineData(45_000, 1, 100, 45_000, 0)]
    public void Insurance_and_patient_shares_always_add_up(int price, int qty, int coverage, int insurance, int patient)
    {
        var a = Account(coverage);
        a.AddCharge(ChargeType.Service, Guid.NewGuid(), "X", "X", qty, price, true);
        var line = Assert.Single(a.Lines);
        Assert.Equal(insurance, line.InsuranceAmount);
        Assert.Equal(patient, line.PatientAmount);
        Assert.Equal(line.Amount, line.InsuranceAmount + line.PatientAmount);
    }

    [Fact]
    public void Uncovered_item_is_paid_in_full_by_patient()
    {
        var a = Account();
        a.AddCharge(ChargeType.Drug, Guid.NewGuid(), "VITC", "Vitamin C", 10, 400, insuranceCovered: false);
        Assert.Equal(4_000, a.Lines[0].PatientAmount);
    }

    [Fact]
    public void Payment_is_refused_when_the_amount_changed_meanwhile()
    {
        var a = Account(0);
        a.AddCharge(ChargeType.Exam, a.Id, "KB01", "Khám", 1, 45_000, true);
        a.AddCharge(ChargeType.Service, Guid.NewGuid(), "XN", "XN", 1, 10_000, true);
        Assert.Throws<DomainException>(() => a.Pay("BL1", PaymentMethod.Cash, 45_000, "TN"));
        Assert.Equal(55_000, a.Pay("BL1", PaymentMethod.Cash, 55_000, "TN").Amount);
        Assert.Throws<DomainException>(() => a.Pay("BL2", PaymentMethod.Cash, 0, "TN"));
    }

    [Fact]
    public void Voiding_paid_charges_leads_to_exactly_one_refund()
    {
        var a = Account(0);
        var source = Guid.NewGuid();
        a.AddCharge(ChargeType.Drug, source, "A", "A", 2, 1_000, true);
        a.AddCharge(ChargeType.Exam, a.Id, "KB", "KB", 1, 45_000, true);
        a.Pay("BL1", PaymentMethod.Cash, 47_000, "TN");
        a.VoidCharges(source);
        a.VoidCharges(source);
        Assert.Equal(2_000, a.Refund("PC1", PaymentMethod.Cash, 2_000, "TN").Amount);
        Assert.Throws<DomainException>(() => a.Refund("PC2", PaymentMethod.Cash, 2_000, "TN"));
    }

    [Fact]
    public void Voiding_unknown_source_fails_so_the_event_is_retried() =>
        Assert.Throws<NotFoundException>(() => Account().VoidCharges(Guid.NewGuid()));
}

using His.SharedKernel;
using Pha.Domain;
using Xunit;

namespace His.UnitTests;

public class PhaTests
{
    private static readonly DateOnly Today = new(2026, 12, 27);

    private static Drug NewDrug(string code = "PARA")
    {
        var d = Drug.Create(code, code, "Paracetamol", "Viên", 500, true, 10);
        d.Receive("L2", Today.AddDays(200), 10, Today, null);
        d.Receive("L1", Today.AddDays(30), 5, Today, null);
        return d;
    }

    private static DispenseOrder Order(params (Drug, int, string)[] lines) =>
        DispenseOrder.Create(Guid.NewGuid(), "DT1", Guid.NewGuid(), "BA1", "AN", "BS A", lines);

    private static Dictionary<Guid, Drug> Stock(params Drug[] drugs) => drugs.ToDictionary(d => d.Id);

    [Fact]
    public void Reserve_takes_earliest_expiry_first()
    {
        var r = NewDrug().Reserve(8, Today);
        Assert.Equal([("L1", 5), ("L2", 3)], r.Select(x => (x.LotNumber, x.Quantity)));
    }

    [Fact]
    public void Expired_batches_are_never_reserved()
    {
        var d = NewDrug();
        var later = Today.AddDays(30);
        Assert.Equal(10, d.AvailableOn(later));
        Assert.Equal("L2", Assert.Single(d.Reserve(8, later)).LotNumber);
    }

    [Fact]
    public void Allocation_is_all_or_nothing()
    {
        var a = NewDrug("A");
        var b = NewDrug("B");
        Assert.False(Order((a, 5, "x"), (b, 99, "x")).TryAllocate(Stock(a, b), Today));
        Assert.Equal(15, a.AvailableOn(Today));
    }

    [Fact]
    public void Dispensing_requires_payment_and_reduces_stock()
    {
        var d = NewDrug();
        var o = Order((d, 8, "x"));
        Assert.True(o.TryAllocate(Stock(d), Today));
        Assert.Throws<DomainException>(() => o.Dispense(Stock(d), "DS", Today));
        o.MarkPaid();
        o.Dispense(Stock(d), "DS", Today);
        Assert.Equal(7, d.Batches.Sum(b => b.OnHand));
        Assert.All(d.Batches, b => Assert.Equal(0, b.Reserved));
        Assert.Throws<DomainException>(() => o.Cancel(Stock(d), "x"));
    }

    [Fact]
    public void Cancelling_returns_reserved_stock()
    {
        var d = NewDrug();
        var o = Order((d, 8, "x"));
        o.TryAllocate(Stock(d), Today);
        o.Cancel(Stock(d), "Khách không lấy");
        Assert.Equal(15, d.AvailableOn(Today));
        Assert.True(Assert.Single(o.DomainEvents.OfType<DispenseOrderCancelledEvent>()).WasPriced);
    }

    [Fact]
    public void Batch_expiring_while_waiting_can_be_replaced()
    {
        var d = NewDrug();
        var o = Order((d, 4, "x"));
        o.TryAllocate(Stock(d), Today);
        o.MarkPaid();
        var later = Today.AddDays(40);
        Assert.Throws<DomainException>(() => o.Dispense(Stock(d), "DS", later));
        o.Reallocate(Stock(d), later);
        o.Dispense(Stock(d), "DS", later);
        Assert.Equal(6, d.AvailableOn(later));
    }

    [Fact]
    public void Hold_names_every_missing_drug_and_reserves_nothing()
    {
        var (a, b, c) = (NewDrug("A"), NewDrug("B"), NewDrug("C"));
        var error = Assert.Throws<DomainException>(() => Order((a, 5, "x"), (b, 99, "x"), (c, 16, "x")).Hold(Stock(a, b, c), Today, DateTime.UtcNow));
        Assert.Contains("B (cần 99, còn 15 Viên)", error.Message);
        Assert.Contains("C (cần 16, còn 15 Viên)", error.Message);
        Assert.DoesNotContain("A (cần", error.Message);
        Assert.Equal(15, a.AvailableOn(Today));
    }

    [Fact]
    public void Hold_is_silent_until_confirmed_and_cannot_be_dispensed()
    {
        var d = NewDrug();
        var o = Order((d, 8, "x"));
        o.Hold(Stock(d), Today, DateTime.UtcNow);
        Assert.Equal(7, d.AvailableOn(Today));
        Assert.Empty(o.DomainEvents);
        o.MarkPaid();
        Assert.Throws<DomainException>(() => o.Dispense(Stock(d), "DS", Today));
        o.Confirm();
        Assert.Single(o.DomainEvents.OfType<DispenseOrderPricedEvent>());
        Assert.Equal(DispenseStatus.AwaitingPayment, o.Status);
        Assert.Throws<DomainException>(() => o.Discard(Stock(d)));
    }

    [Fact]
    public void Discarded_hold_returns_stock()
    {
        var d = NewDrug();
        var o = Order((d, 8, "x"));
        o.Hold(Stock(d), Today, DateTime.UtcNow);
        o.Discard(Stock(d));
        Assert.Equal(15, d.AvailableOn(Today));
    }

    [Fact]
    public void Same_lot_cannot_have_two_expiry_dates() =>
        Assert.Throws<DomainException>(() => NewDrug().Receive("l1", Today.AddDays(99), 1, Today, null));
}

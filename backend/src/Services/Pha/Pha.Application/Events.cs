using His.Application;
using His.Contracts;
using His.SharedKernel;
using Pha.Domain;

namespace Pha.Application;

internal sealed class PublishToOtherServices(IEventOutbox outbox, ICurrentUser user) :
    IDomainEventHandler<DrugChangedEvent>, IDomainEventHandler<DispenseOrderPricedEvent>,
    IDomainEventHandler<DispenseOrderCancelledEvent>, IDomainEventHandler<DispensedEvent>
{
    public Task HandleAsync(DrugChangedEvent e, CancellationToken ct) =>
        Enqueue(new DrugCatalogChanged(e.Drug.Code, e.Drug.Name, e.Drug.ActiveIngredient, e.Drug.Unit, e.Drug.IsActive));

    public Task HandleAsync(DispenseOrderPricedEvent e, CancellationToken ct) =>
        Enqueue(new DispenseOrderPriced(e.Order.Id, e.Order.EncounterId, e.Order.Lines.Select(l =>
            new PricedDrug(l.DrugCode, l.DrugName, l.Unit, l.Quantity, l.UnitPrice, l.InsuranceCovered)).ToList()));

    public Task HandleAsync(DispenseOrderCancelledEvent e, CancellationToken ct) =>
        Enqueue(new DispenseOrderCancelled(e.Order.Id, e.Order.EncounterId, e.Order.CancelReason!, e.WasPriced));

    public Task HandleAsync(DispensedEvent e, CancellationToken ct) => Enqueue(new PrescriptionDispensed(e.Order.Id, user.FullName));

    private Task Enqueue(IntegrationEvent e)
    {
        outbox.Enqueue(e);
        return Task.CompletedTask;
    }
}

internal sealed class WriteStockLedger(IStockLedger ledger, ICurrentUser user) : IDomainEventHandler<StockMovedEvent>
{
    public Task HandleAsync(StockMovedEvent e, CancellationToken ct)
    {
        ledger.Append(new StockMovement(e, user.UserName));
        return Task.CompletedTask;
    }
}

internal sealed class PrescriptionIntake(IDispenseOrderRepository orders, IDrugRepository drugs) :
    IIntegrationEventHandler<PrescriptionIssued>, IIntegrationEventHandler<ChargesSettled>
{
    public async Task HandleAsync(PrescriptionIssued e, CancellationToken ct)
    {
        // Thường gặp: thuốc đã được giữ trước khi EMR lưu đơn, chỉ cần xác nhận.
        if (await orders.FindAsync(e.PrescriptionId, ct) is { } held)
        {
            if (held.Status == DispenseStatus.Held) held.Confirm();
            return;
        }

        // Hiếm gặp: phiếu giữ đã hết hạn trước khi event tới (PHA ngừng lâu). Đơn đã lưu nên vẫn phải nhận,
        // giữ hàng lại từ đầu; nếu lúc này thiếu thì dược sĩ thấy trạng thái "Thiếu thuốc".
        List<(Drug, int, string)> lines = [];
        foreach (var item in e.Items)
            lines.Add((await drugs.ByCodeAsync(item.DrugCode, ct) ?? throw new NotFoundException($"thuốc {item.DrugCode}"), item.Quantity, item.Dosage));
        var order = DispenseOrder.Create(e.PrescriptionId, e.PrescriptionCode, e.EncounterId, e.EncounterCode, e.PatientName, e.DoctorName, lines);
        order.TryAllocate(lines.Select(l => l.Item1).ToDictionary(d => d.Id), Clock.Today);
        orders.Add(order);
    }

    public async Task HandleAsync(ChargesSettled e, CancellationToken ct)
    {
        foreach (var id in e.PrescriptionIds) (await orders.GetAsync(id, "phiếu cấp phát", ct)).MarkPaid();
    }
}

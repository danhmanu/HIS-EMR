using His.Application;
using His.SharedKernel;
using Pha.Domain;

namespace Pha.Application;

public sealed record HoldLineInput(string DrugCode, int Quantity, string Dosage);
public sealed record HoldInput(Guid PrescriptionId, string PrescriptionCode, Guid EncounterId, string EncounterCode,
    string PatientName, string DoctorName, IReadOnlyList<HoldLineInput> Items);

public sealed record HoldStock(HoldInput Input, DateTime Until) : IRequest<Guid>;
public sealed record ReleaseHold(Guid Id) : IRequest<Guid>;
public sealed record ReleaseExpiredHolds : IRequest<int>;

internal sealed class StockHoldHandlers(IDispenseOrderRepository orders, IDrugRepository drugs, IUnitOfWork uow) :
    IRequestHandler<HoldStock, Guid>, IRequestHandler<ReleaseHold, Guid>, IRequestHandler<ReleaseExpiredHolds, int>
{
    public async Task<Guid> HandleAsync(HoldStock r, CancellationToken ct)
    {
        var i = r.Input;
        // Gọi lặp lại cho cùng một đơn không giữ thêm.
        if (await orders.FindAsync(i.PrescriptionId, ct) is not null) return i.PrescriptionId;

        List<(Drug Drug, int Quantity, string Dosage)> lines = [];
        foreach (var item in i.Items)
        {
            var drug = await drugs.ByCodeAsync(item.DrugCode, ct) ?? throw new NotFoundException($"thuốc {item.DrugCode} trong kho");
            Guard.Against(!drug.IsActive, $"{drug.Name} đã ngừng sử dụng.");
            lines.Add((drug, item.Quantity, item.Dosage));
        }
        var order = DispenseOrder.Create(i.PrescriptionId, i.PrescriptionCode, i.EncounterId, i.EncounterCode, i.PatientName, i.DoctorName, lines);
        order.Hold(lines.ToDictionary(l => l.Drug.Id, l => l.Drug), Clock.Today, r.Until);
        orders.Add(order);
        await uow.CommitAsync(ct);
        return order.Id;
    }

    public async Task<Guid> HandleAsync(ReleaseHold r, CancellationToken ct)
    {
        await DiscardAsync(r.Id, ct);
        await uow.CommitAsync(ct);
        return r.Id;
    }

    public async Task<int> HandleAsync(ReleaseExpiredHolds r, CancellationToken ct)
    {
        var expired = await orders.ExpiredHoldsAsync(DateTime.UtcNow, ct);
        foreach (var id in expired) await DiscardAsync(id, ct);
        await uow.CommitAsync(ct);
        return expired.Count;
    }

    private async Task DiscardAsync(Guid id, CancellationToken ct)
    {
        // Đã xác nhận hoặc đã bỏ rồi thì không còn gì để trả.
        if (await orders.FindAsync(id, ct) is not { Status: DispenseStatus.Held } order) return;
        order.Discard(await drugs.ByIdsAsync(order.Lines.Select(l => l.DrugId), ct));
        orders.Remove(order);
    }
}

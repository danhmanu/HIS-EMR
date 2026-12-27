using His.Application;
using His.SharedKernel;
using Pha.Domain;

namespace Pha.Application;

public sealed record DrugInput(string? Code, string? Name, string? ActiveIngredient, string? Unit, decimal UnitPrice, bool InsuranceCovered, int MinStock, bool IsActive = true);
public sealed record CreateDrug(DrugInput Input) : IRequest<Guid>;
public sealed record UpdateDrug(Guid Id, DrugInput Input) : IRequest<Guid>;
public sealed record ReceiptInput(string? LotNumber, DateOnly ExpiryDate, int Quantity, string? Reference);
public sealed record ReceiveStock(Guid DrugId, ReceiptInput Input) : IRequest<Guid>;

internal sealed class DrugHandlers(IDrugRepository drugs, IUnitOfWork uow) :
    IRequestHandler<CreateDrug, Guid>, IRequestHandler<UpdateDrug, Guid>, IRequestHandler<ReceiveStock, Guid>
{
    public async Task<Guid> HandleAsync(CreateDrug r, CancellationToken ct)
    {
        var i = r.Input;
        var drug = Drug.Create(i.Code, i.Name, i.ActiveIngredient, i.Unit, i.UnitPrice, i.InsuranceCovered, i.MinStock);
        Guard.Against(await drugs.ByCodeAsync(drug.Code, ct) is not null, $"Mã thuốc {drug.Code} đã tồn tại.");
        drugs.Add(drug);
        await uow.CommitAsync(ct);
        return drug.Id;
    }

    public async Task<Guid> HandleAsync(UpdateDrug r, CancellationToken ct)
    {
        var i = r.Input;
        var drug = await drugs.GetAsync(r.Id, "thuốc", ct);
        drug.Update(i.Name, i.ActiveIngredient, i.Unit, i.UnitPrice, i.InsuranceCovered, i.MinStock, i.IsActive);
        await uow.CommitAsync(ct);
        return drug.Id;
    }

    public async Task<Guid> HandleAsync(ReceiveStock r, CancellationToken ct)
    {
        var drug = await drugs.GetAsync(r.DrugId, "thuốc", ct);
        drug.Receive(r.Input.LotNumber, r.Input.ExpiryDate, r.Input.Quantity, Clock.Today, r.Input.Reference);
        await uow.CommitAsync(ct);
        return drug.Id;
    }
}

public sealed record AllocateOrder(Guid Id) : IRequest<Guid>;
public sealed record DispenseOrderCommand(Guid Id) : IRequest<Guid>;
public sealed record CancelDispenseOrder(Guid Id, string? Reason) : IRequest<Guid>;

internal sealed class DispenseHandlers(IDispenseOrderRepository orders, IDrugRepository drugs, ICurrentUser user, IUnitOfWork uow) :
    IRequestHandler<AllocateOrder, Guid>, IRequestHandler<DispenseOrderCommand, Guid>, IRequestHandler<CancelDispenseOrder, Guid>
{
    public Task<Guid> HandleAsync(AllocateOrder r, CancellationToken ct) => ChangeAsync(r.Id, (order, stock) =>
    {
        if (order.Status != DispenseStatus.OutOfStock) order.Reallocate(stock, Clock.Today);
        else Guard.Against(!order.TryAllocate(stock, Clock.Today), "Vẫn chưa đủ tồn kho cho phiếu này.");
    }, ct);

    public Task<Guid> HandleAsync(DispenseOrderCommand r, CancellationToken ct) =>
        ChangeAsync(r.Id, (order, stock) => order.Dispense(stock, user.FullName, Clock.Today), ct);

    public Task<Guid> HandleAsync(CancelDispenseOrder r, CancellationToken ct) =>
        ChangeAsync(r.Id, (order, stock) => order.Cancel(stock, r.Reason), ct);

    private async Task<Guid> ChangeAsync(Guid id, Action<DispenseOrder, IReadOnlyDictionary<Guid, Drug>> change, CancellationToken ct)
    {
        var order = await orders.GetAsync(id, "phiếu cấp phát", ct);
        change(order, await drugs.ByIdsAsync(order.Lines.Select(l => l.DrugId), ct));
        await uow.CommitAsync(ct);
        return id;
    }
}

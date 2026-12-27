using His.Application;
using His.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Pha.Application;
using Pha.Domain;

namespace Pha.Infrastructure;

internal sealed class DrugRepository(PhaDbContext db) : Repository<Drug>(db), IDrugRepository
{
    protected override IQueryable<Drug> Query => base.Query.Include(x => x.Batches);
    public Task<Drug?> ByCodeAsync(string code, CancellationToken ct) => Query.FirstOrDefaultAsync(x => x.Code == code, ct);

    public async Task<IReadOnlyDictionary<Guid, Drug>> ByIdsAsync(IEnumerable<Guid> ids, CancellationToken ct)
    {
        var list = ids.ToList();
        return await Query.Where(x => list.Contains(x.Id)).ToDictionaryAsync(x => x.Id, ct);
    }
}

internal sealed class DispenseOrderRepository(PhaDbContext db) : Repository<DispenseOrder>(db), IDispenseOrderRepository
{
    protected override IQueryable<DispenseOrder> Query => base.Query.Include(x => x.Lines);

    public async Task<IReadOnlyList<Guid>> ExpiredHoldsAsync(DateTime now, CancellationToken ct) =>
        await base.Query.Where(x => x.Status == DispenseStatus.Held && x.HeldUntil < now).OrderBy(x => x.HeldUntil).Select(x => x.Id).Take(100).ToListAsync(ct);

    public void Remove(DispenseOrder order) => db.Remove(order);
}

internal sealed class StockLedger(PhaDbContext db) : IStockLedger
{
    public void Append(StockMovement movement) => db.StockMovements.Add(movement);
}

internal sealed class PhaQueries(PhaDbContext db) : IPhaQueries
{
    public async Task<IReadOnlyList<DrugDto>> DrugsAsync(string? search, CancellationToken ct)
    {
        var s = search?.Trim() ?? "";
        var drugs = await db.Drugs.AsNoTracking().Include(d => d.Batches)
            .Where(d => d.Code.StartsWith(s) || d.Name.Contains(s) || d.ActiveIngredient.Contains(s)).OrderBy(d => d.Name).Take(200).ToListAsync(ct);
        return drugs.Select(d => new DrugDto(d.Id, d.Code, d.Name, d.ActiveIngredient, d.Unit, d.UnitPrice, d.InsuranceCovered, d.MinStock, d.IsActive,
            d.AvailableOn(Clock.Today), d.Batches.Where(b => b.OnHand > 0).OrderBy(b => b.ExpiryDate)
                .Select(b => new BatchDto(b.LotNumber, b.ExpiryDate, b.OnHand, b.Reserved)).ToList())).ToList();
    }

    public async Task<IReadOnlyList<AvailabilityDto>> AvailabilityAsync(IReadOnlyList<string> codes, CancellationToken ct)
    {
        var drugs = await db.Drugs.AsNoTracking().Include(d => d.Batches).Where(d => codes.Contains(d.Code)).ToListAsync(ct);
        return drugs.Select(d => new AvailabilityDto(d.Code, d.AvailableOn(Clock.Today))).ToList();
    }

    public async Task<IReadOnlyList<StockMovementDto>> MovementsAsync(Guid drugId, CancellationToken ct) =>
        await db.StockMovements.Where(m => m.DrugId == drugId).OrderByDescending(m => m.Id).Take(200)
            .Select(m => new StockMovementDto(m.LotNumber, m.Type, m.Quantity, m.BalanceAfter, m.Reference, m.UserName, m.At)).ToListAsync(ct);

    public async Task<IReadOnlyList<DispenseOrderDto>> DispenseOrdersAsync(DispenseStatus? status, CancellationToken ct)
    {
        var orders = await db.DispenseOrders.AsNoTracking().Include(o => o.Lines).Where(o => o.Status != DispenseStatus.Held && (status == null || o.Status == status))
            .OrderByDescending(o => o.CreatedAt).Take(100).ToListAsync(ct);
        return orders.Select(o => new DispenseOrderDto(o.Id, o.PrescriptionCode, o.EncounterCode, o.PatientName, o.DoctorName, o.Status, o.CancelReason,
            o.DispensedBy, o.DispensedAt, o.CreatedAt, o.Lines.Select(l => new DispenseLineDto(l.DrugCode, l.DrugName, l.Unit, l.Quantity, l.Dosage,
                l.UnitPrice, l.Reservations)).ToList())).ToList();
    }
}

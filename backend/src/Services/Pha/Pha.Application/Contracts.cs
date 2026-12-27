using His.Application;
using Pha.Domain;

namespace Pha.Application;

public interface IDrugRepository : IRepository<Drug>
{
    Task<Drug?> ByCodeAsync(string code, CancellationToken ct);
    Task<IReadOnlyDictionary<Guid, Drug>> ByIdsAsync(IEnumerable<Guid> ids, CancellationToken ct);
}

public interface IDispenseOrderRepository : IRepository<DispenseOrder>
{
    Task<IReadOnlyList<Guid>> ExpiredHoldsAsync(DateTime now, CancellationToken ct);
    void Remove(DispenseOrder order);
}

public interface IStockLedger
{
    void Append(StockMovement movement);
}

public interface IPhaQueries
{
    Task<IReadOnlyList<DrugDto>> DrugsAsync(string? search, CancellationToken ct);
    Task<IReadOnlyList<AvailabilityDto>> AvailabilityAsync(IReadOnlyList<string> codes, CancellationToken ct);
    Task<IReadOnlyList<StockMovementDto>> MovementsAsync(Guid drugId, CancellationToken ct);
    Task<IReadOnlyList<DispenseOrderDto>> DispenseOrdersAsync(DispenseStatus? status, CancellationToken ct);
}

public sealed record BatchDto(string LotNumber, DateOnly ExpiryDate, int OnHand, int Reserved);
public sealed record DrugDto(Guid Id, string Code, string Name, string ActiveIngredient, string Unit, decimal UnitPrice,
    bool InsuranceCovered, int MinStock, bool IsActive, int Available, IReadOnlyList<BatchDto> Batches);
public sealed record AvailabilityDto(string Code, int Available);
public sealed record StockMovementDto(string LotNumber, StockMovementType Type, int Quantity, int BalanceAfter, string Reference, string UserName, DateTime At);
public sealed record DispenseLineDto(string DrugCode, string DrugName, string Unit, int Quantity, string Dosage, decimal UnitPrice,
    IReadOnlyList<BatchReservation> Reservations);
public sealed record DispenseOrderDto(Guid Id, string PrescriptionCode, string EncounterCode, string PatientName, string DoctorName,
    DispenseStatus Status, string? CancelReason, string? DispensedBy, DateTime? DispensedAt, DateTime CreatedAt, IReadOnlyList<DispenseLineDto> Lines);

public static class Clock
{
    /// <summary>Ngày hiện tại theo giờ Việt Nam, dùng để xét hạn thuốc.</summary>
    public static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7));
}

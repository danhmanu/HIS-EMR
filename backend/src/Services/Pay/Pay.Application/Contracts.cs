using His.Application;
using Pay.Domain;

namespace Pay.Application;

public interface IBillingAccountRepository : IRepository<BillingAccount>;

public interface IPriceList
{
    Task<ServicePrice?> FindAsync(string code, CancellationToken ct);
    void Add(ServicePrice price);
}

public interface IPayQueries
{
    Task<IReadOnlyList<AccountSummaryDto>> AccountsAsync(AccountFilter filter, CancellationToken ct);
    Task<AccountDto?> AccountAsync(Guid id, CancellationToken ct);
    Task<IReadOnlyList<PriceDto>> PricesAsync(CancellationToken ct);
    Task<DailyReportDto> DailyReportAsync(DateOnly date, CancellationToken ct);
}

/// <param name="OnlyDue">Chỉ hồ sơ còn khoản chờ thu hoặc chờ hoàn.</param>
public sealed record AccountFilter(string? Search, bool OnlyDue);
public sealed record AccountSummaryDto(Guid Id, string EncounterCode, string PatientCode, string PatientName, int CoveragePercent,
    decimal AmountDue, decimal RefundDue, bool HasPending, DateTime OpenedAt);
public sealed record ChargeLineDto(Guid Id, ChargeType Type, string Code, string Name, int Quantity, decimal UnitPrice, int CoveragePercent,
    decimal Amount, decimal InsuranceAmount, decimal PatientAmount, ChargeStatus Status, DateTime CreatedAt);
public sealed record PaymentDto(Guid Id, string Code, PaymentKind Kind, PaymentMethod Method, decimal Amount, string CashierName, DateTime CreatedAt);
public sealed record AccountDto(Guid Id, string EncounterCode, string PatientCode, string PatientName, int CoveragePercent, string? InsuranceNumber,
    DateTime OpenedAt, IReadOnlyList<ChargeLineDto> Lines, IReadOnlyList<PaymentDto> Payments);
public sealed record PriceDto(string Code, string Name, decimal UnitPrice, bool InsuranceCovered);
public sealed record MethodTotalDto(PaymentMethod Method, decimal Collected, decimal Refunded);
public sealed record DailyReportDto(DateOnly Date, int PaymentCount, decimal Collected, decimal Refunded, IReadOnlyList<MethodTotalDto> ByMethod);

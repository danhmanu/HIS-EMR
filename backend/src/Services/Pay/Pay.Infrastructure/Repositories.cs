using His.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Pay.Application;
using Pay.Domain;

namespace Pay.Infrastructure;

internal sealed class BillingAccountRepository(PayDbContext db) : Repository<BillingAccount>(db), IBillingAccountRepository
{
    protected override IQueryable<BillingAccount> Query => base.Query.Include(x => x.Lines).Include(x => x.Payments).AsSplitQuery();
}

internal sealed class PriceList(PayDbContext db) : IPriceList
{
    public async Task<ServicePrice?> FindAsync(string code, CancellationToken ct) => await db.Prices.FindAsync([code], ct);
    public void Add(ServicePrice price) => db.Prices.Add(price);
}

internal sealed class PayQueries(PayDbContext db) : IPayQueries
{
    public async Task<IReadOnlyList<AccountSummaryDto>> AccountsAsync(AccountFilter f, CancellationToken ct)
    {
        var q = db.Accounts.AsNoTracking();
        if (f.Search?.Trim() is { Length: > 0 } s) q = q.Where(a => a.PatientName.Contains(s) || a.PatientCode == s || a.EncounterCode == s);
        if (f.OnlyDue) q = q.Where(a => a.Lines.Any(l => l.Status == ChargeStatus.Pending || l.Status == ChargeStatus.RefundDue));
        return await q.OrderByDescending(a => a.OpenedAt).Take(100).Select(a => new AccountSummaryDto(a.Id, a.EncounterCode, a.PatientCode, a.PatientName,
            a.CoveragePercent,
            a.Lines.Where(l => l.Status == ChargeStatus.Pending).Sum(l => l.PatientAmount),
            a.Lines.Where(l => l.Status == ChargeStatus.RefundDue).Sum(l => l.PatientAmount),
            a.Lines.Any(l => l.Status == ChargeStatus.Pending), a.OpenedAt)).ToListAsync(ct);
    }

    public async Task<AccountDto?> AccountAsync(Guid id, CancellationToken ct) =>
        await db.Accounts.AsNoTracking().Include(a => a.Lines).Include(a => a.Payments).AsSplitQuery().FirstOrDefaultAsync(x => x.Id == id, ct) is { } a
            ? new AccountDto(a.Id, a.EncounterCode, a.PatientCode, a.PatientName, a.CoveragePercent, a.InsuranceNumber, a.OpenedAt,
                a.Lines.OrderBy(l => l.CreatedAt).Select(l => new ChargeLineDto(l.Id, l.Type, l.Code, l.Name, l.Quantity, l.UnitPrice, l.CoveragePercent,
                    l.Amount, l.InsuranceAmount, l.PatientAmount, l.Status, l.CreatedAt)).ToList(),
                a.Payments.OrderBy(p => p.CreatedAt).Select(p => new PaymentDto(p.Id, p.Code, p.Kind, p.Method, p.Amount, p.CashierName, p.CreatedAt)).ToList())
            : null;

    public async Task<IReadOnlyList<PriceDto>> PricesAsync(CancellationToken ct) =>
        await db.Prices.OrderBy(p => p.Code).Select(p => new PriceDto(p.Code, p.Name, p.UnitPrice, p.InsuranceCovered)).ToListAsync(ct);

    public async Task<DailyReportDto> DailyReportAsync(DateOnly date, CancellationToken ct)
    {
        var from = date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc).AddHours(-7);
        var to = from.AddDays(1);
        var groups = await db.Payments.Where(p => p.CreatedAt >= from && p.CreatedAt < to).GroupBy(p => new { p.Method, p.Kind })
            .Select(g => new { g.Key.Method, g.Key.Kind, Total = g.Sum(p => p.Amount), Count = g.Count() }).ToListAsync(ct);
        decimal Total(PaymentKind kind) => groups.Where(g => g.Kind == kind).Sum(g => g.Total);
        return new DailyReportDto(date, groups.Where(g => g.Kind == PaymentKind.Payment).Sum(g => g.Count), Total(PaymentKind.Payment), Total(PaymentKind.Refund),
            groups.GroupBy(g => g.Method).Select(m => new MethodTotalDto(m.Key, m.Where(g => g.Kind == PaymentKind.Payment).Sum(g => g.Total),
                m.Where(g => g.Kind == PaymentKind.Refund).Sum(g => g.Total))).ToList());
    }
}

/// <summary>Bảng giá mẫu cho môi trường phát triển, không phải giá quy định.</summary>
public static class PaySeed
{
    public static async Task RunAsync(PayDbContext db)
    {
        if (await db.Prices.AnyAsync()) return;
        db.Prices.AddRange(
            new("KB01", "Khám bệnh", 45_000, true), new("KB02", "Khám cấp cứu", 100_000, true),
            new("XN01", "Tổng phân tích tế bào máu", 48_000, true), new("XN02", "Định lượng Glucose máu", 22_000, true),
            new("XN03", "Định lượng HbA1c", 105_000, true), new("XN04", "Bộ mỡ máu", 108_000, true),
            new("XN05", "Tổng phân tích nước tiểu", 28_000, true), new("XN06", "Đo hoạt độ AST, ALT", 44_000, true),
            new("HA01", "Chụp X-quang ngực thẳng", 68_000, true), new("HA02", "Siêu âm ổ bụng", 58_000, true),
            new("HA03", "Điện tâm đồ", 39_000, true), new("TT01", "Khí dung", 27_000, true), new("TT02", "Thay băng vết thương", 65_000, false));
        await db.SaveChangesAsync();
    }
}

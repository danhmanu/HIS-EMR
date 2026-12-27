using His.Application;
using His.Contracts;
using His.SharedKernel;
using Pay.Domain;

namespace Pay.Application;

public sealed record PaymentInput(PaymentMethod Method, decimal ExpectedAmount);
public sealed record CollectPayment(Guid AccountId, PaymentInput Input) : IRequest<string>;
public sealed record RefundPayment(Guid AccountId, PaymentInput Input) : IRequest<string>;
public sealed record PriceInput(string? Name, decimal UnitPrice, bool InsuranceCovered);
public sealed record SetServicePrice(string Code, PriceInput Input) : IRequest<string>;

internal sealed class PaymentHandlers(IBillingAccountRepository accounts, IPriceList prices, ICodeGenerator codes, ICurrentUser user, IUnitOfWork uow) :
    IRequestHandler<CollectPayment, string>, IRequestHandler<RefundPayment, string>, IRequestHandler<SetServicePrice, string>
{
    public async Task<string> HandleAsync(CollectPayment r, CancellationToken ct)
    {
        var account = await accounts.GetAsync(r.AccountId, "hồ sơ viện phí", ct);
        var payment = account.Pay(await codes.NextAsync("BL", ct), r.Input.Method, r.Input.ExpectedAmount, user.FullName);
        await uow.CommitAsync(ct);
        return payment.Code;
    }

    public async Task<string> HandleAsync(RefundPayment r, CancellationToken ct)
    {
        var account = await accounts.GetAsync(r.AccountId, "hồ sơ viện phí", ct);
        var payment = account.Refund(await codes.NextAsync("PC", ct), r.Input.Method, r.Input.ExpectedAmount, user.FullName);
        await uow.CommitAsync(ct);
        return payment.Code;
    }

    public async Task<string> HandleAsync(SetServicePrice r, CancellationToken ct)
    {
        var i = r.Input;
        if (await prices.FindAsync(r.Code, ct) is { } price) price.Change(i.Name, i.UnitPrice, i.InsuranceCovered);
        else prices.Add(new ServicePrice(r.Code, i.Name, i.UnitPrice, i.InsuranceCovered));
        await uow.CommitAsync(ct);
        return r.Code;
    }
}

internal sealed class PublishSettlement(IEventOutbox outbox) : IDomainEventHandler<ChargesSettledEvent>
{
    public Task HandleAsync(ChargesSettledEvent e, CancellationToken ct)
    {
        List<Guid> Sources(ChargeType type) => e.Lines.Where(l => l.Type == type).Select(l => l.SourceId).Distinct().ToList();
        outbox.Enqueue(new ChargesSettled(e.EncounterId, Sources(ChargeType.Service), Sources(ChargeType.Drug)));
        return Task.CompletedTask;
    }
}

/// <summary>
/// Ghi phí từ hoạt động ở EMR và PHA. Event giữa hai service có thể tới sai thứ tự; khi thiếu dữ liệu
/// thì ném NotFoundException để bên gửi gửi lại sau.
/// </summary>
internal sealed class ChargeCapture(IBillingAccountRepository accounts, IPriceList prices) :
    IIntegrationEventHandler<EncounterRegistered>, IIntegrationEventHandler<EncounterCancelled>,
    IIntegrationEventHandler<ServiceOrdered>, IIntegrationEventHandler<ServiceOrderCancelled>,
    IIntegrationEventHandler<DispenseOrderPriced>, IIntegrationEventHandler<DispenseOrderCancelled>
{
    public async Task HandleAsync(EncounterRegistered e, CancellationToken ct)
    {
        var account = BillingAccount.Open(e.EncounterId, e.EncounterCode, e.PatientCode, e.PatientName, e.CoveragePercent, e.InsuranceNumber);
        var price = await PriceAsync(e.ExamServiceCode, ct);
        account.AddCharge(ChargeType.Exam, e.EncounterId, price.Code, price.Name, 1, price.UnitPrice, price.InsuranceCovered);
        accounts.Add(account);
    }

    public async Task HandleAsync(EncounterCancelled e, CancellationToken ct) => (await AccountAsync(e.EncounterId, ct)).VoidCharges(e.EncounterId);

    public async Task HandleAsync(ServiceOrdered e, CancellationToken ct)
    {
        var price = await PriceAsync(e.ServiceCode, ct);
        (await AccountAsync(e.EncounterId, ct)).AddCharge(ChargeType.Service, e.OrderId, e.ServiceCode, e.ServiceName, e.Quantity, price.UnitPrice, price.InsuranceCovered);
    }

    public async Task HandleAsync(ServiceOrderCancelled e, CancellationToken ct) => (await AccountAsync(e.EncounterId, ct)).VoidCharges(e.OrderId);

    public async Task HandleAsync(DispenseOrderPriced e, CancellationToken ct)
    {
        var account = await AccountAsync(e.EncounterId, ct);
        foreach (var d in e.Items)
            account.AddCharge(ChargeType.Drug, e.PrescriptionId, d.DrugCode, d.DrugName, d.Quantity, d.UnitPrice, d.InsuranceCovered);
    }

    public async Task HandleAsync(DispenseOrderCancelled e, CancellationToken ct)
    {
        if (e.WasPriced) (await AccountAsync(e.EncounterId, ct)).VoidCharges(e.PrescriptionId);
    }

    private Task<BillingAccount> AccountAsync(Guid id, CancellationToken ct) => accounts.GetAsync(id, "hồ sơ viện phí", ct);

    private async Task<ServicePrice> PriceAsync(string code, CancellationToken ct) =>
        await prices.FindAsync(code, ct) ?? throw new NotFoundException($"giá dịch vụ {code}");
}

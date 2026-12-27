using Emr.Domain;
using His.Application;
using His.SharedKernel;

namespace Emr.Application;

public sealed record OrderServices(Guid EncounterId, IReadOnlyList<string>? ServiceCodes) : IRequest<IReadOnlyList<Guid>>;
public sealed record CompleteServiceOrder(Guid Id, string? Result, string? Conclusion) : IRequest<Guid>;
public sealed record CancelServiceOrder(Guid Id) : IRequest<Guid>;

public sealed record PrescribeItem(string? DrugCode, int Quantity, string? Dosage);
public sealed record PrescribeInput(IReadOnlyList<PrescribeItem>? Items, string? Advice, string? AllergyOverrideReason);
public sealed record Prescribe(Guid EncounterId, PrescribeInput Input) : IRequest<Guid>;

internal sealed class OrderHandlers(
    IEncounterRepository encounters, IPatientRepository patients, IServiceOrderRepository orders, IPrescriptionRepository prescriptions,
    ICatalogRepository catalogs, IPharmacyStock pharmacy, ICodeGenerator codes, ICurrentUser user, IAccessAudit audit, IUnitOfWork uow) :
    IRequestHandler<OrderServices, IReadOnlyList<Guid>>, IRequestHandler<CompleteServiceOrder, Guid>,
    IRequestHandler<CancelServiceOrder, Guid>, IRequestHandler<Prescribe, Guid>
{
    public async Task<IReadOnlyList<Guid>> HandleAsync(OrderServices r, CancellationToken ct)
    {
        Guard.Against(r.ServiceCodes is not { Count: > 0 }, "Chưa chọn dịch vụ.");
        var encounter = await encounters.GetAsync(r.EncounterId, "lượt khám", ct);
        List<Guid> ids = [];
        foreach (var code in r.ServiceCodes!.Distinct())
        {
            var order = ServiceOrder.Create(encounter, await catalogs.ServiceAsync(code, ct), 1, user.FullName);
            orders.Add(order);
            ids.Add(order.Id);
        }
        audit.Record("Chỉ định dịch vụ", encounter.Id);
        await uow.CommitAsync(ct);
        return ids;
    }

    public async Task<Guid> HandleAsync(CompleteServiceOrder r, CancellationToken ct)
    {
        var order = await orders.GetAsync(r.Id, "chỉ định", ct);
        order.Complete(r.Result, r.Conclusion, user.FullName);
        audit.Record("Trả kết quả " + order.ServiceName, order.EncounterId);
        await uow.CommitAsync(ct);
        return order.Id;
    }

    public async Task<Guid> HandleAsync(CancelServiceOrder r, CancellationToken ct)
    {
        var order = await orders.GetAsync(r.Id, "chỉ định", ct);
        order.Cancel();
        audit.Record("Hủy chỉ định " + order.ServiceName, order.EncounterId);
        await uow.CommitAsync(ct);
        return order.Id;
    }

    public async Task<Guid> HandleAsync(Prescribe r, CancellationToken ct)
    {
        var encounter = await encounters.GetAsync(r.EncounterId, "lượt khám", ct);
        var patient = await patients.GetAsync(encounter.PatientId, "người bệnh", ct);
        List<(DrugReference, int, string?)> lines = [];
        foreach (var item in r.Input.Items ?? [])
        {
            var drug = await catalogs.DrugAsync(Guard.Required(item.DrugCode, "Mã thuốc", 30), ct);
            if (drug is not { IsActive: true }) throw new DomainException($"Thuốc {item.DrugCode} không có hoặc đã ngừng sử dụng.");
            lines.Add((drug, item.Quantity, item.Dosage));
        }
        var prescription = Prescription.Issue(await codes.NextAsync("DT", ct), encounter, patient, user.FullName, lines,
            r.Input.Advice, r.Input.AllergyOverrideReason);

        // Kiểm tra xong mọi quy tắc y khoa mới giữ thuốc; giữ được thuốc mới lưu đơn.
        await pharmacy.HoldAsync(new StockHold(prescription.Id, prescription.Code, encounter.Id, encounter.Code, patient.FullName,
            prescription.DoctorName, prescription.Items.Select(i => new HoldLine(i.DrugCode, i.Quantity, i.Dosage)).ToList()), ct);
        try
        {
            prescriptions.Add(prescription);
            audit.Record("Kê đơn " + prescription.Code, encounter.Id);
            await uow.CommitAsync(ct);
        }
        catch
        {
            await pharmacy.ReleaseAsync(prescription.Id);
            throw;
        }
        return prescription.Id;
    }
}

using Emr.Domain;
using His.Application;
using His.Contracts;
using His.SharedKernel;

namespace Emr.Application;

/// <summary>Domain event của EMR được dịch thành integration event và ghi vào outbox trong cùng transaction.</summary>
internal sealed class PublishToOtherServices(IEventOutbox outbox) :
    IDomainEventHandler<EncounterRegisteredEvent>, IDomainEventHandler<EncounterCancelledEvent>,
    IDomainEventHandler<ServiceOrderedEvent>, IDomainEventHandler<ServiceOrderCancelledEvent>,
    IDomainEventHandler<PrescriptionIssuedEvent>
{
    public Task HandleAsync(EncounterRegisteredEvent e, CancellationToken ct) => Enqueue(new EncounterRegistered(
        e.Encounter.Id, e.Encounter.Code, e.Patient.Code, e.Patient.FullName, e.Encounter.CoveragePercent,
        e.Encounter.InsuranceNumber, e.Encounter.ExamServiceCode));

    public Task HandleAsync(EncounterCancelledEvent e, CancellationToken ct) => Enqueue(new EncounterCancelled(e.EncounterId));

    public Task HandleAsync(ServiceOrderedEvent e, CancellationToken ct) => Enqueue(new ServiceOrdered(
        e.Order.Id, e.Order.EncounterId, e.Order.ServiceCode, e.Order.ServiceName, e.Order.Quantity));

    public Task HandleAsync(ServiceOrderCancelledEvent e, CancellationToken ct) =>
        Enqueue(new ServiceOrderCancelled(e.Order.Id, e.Order.EncounterId));

    public Task HandleAsync(PrescriptionIssuedEvent e, CancellationToken ct) => Enqueue(new PrescriptionIssued(
        e.Prescription.Id, e.Prescription.Code, e.Encounter.Id, e.Encounter.Code, e.Patient.FullName, e.Prescription.DoctorName,
        e.Prescription.Items.Select(i => new PrescribedDrug(i.DrugCode, i.Quantity, i.Dosage)).ToList()));

    private Task Enqueue(IntegrationEvent e)
    {
        outbox.Enqueue(e);
        return Task.CompletedTask;
    }
}

internal sealed class DrugCatalogSync(ICatalogRepository catalogs) : IIntegrationEventHandler<DrugCatalogChanged>
{
    public async Task HandleAsync(DrugCatalogChanged e, CancellationToken ct)
    {
        var drug = await catalogs.DrugAsync(e.Code, ct);
        if (drug is null) catalogs.AddDrug(drug = new DrugReference(e.Code));
        drug.Apply(e.Name, e.ActiveIngredient, e.Unit, e.IsActive, e.OccurredAt);
    }
}

internal sealed class OrderStatusSync(IServiceOrderRepository orders, IPrescriptionRepository prescriptions) :
    IIntegrationEventHandler<ChargesSettled>, IIntegrationEventHandler<PrescriptionDispensed>,
    IIntegrationEventHandler<DispenseOrderCancelled>
{
    public async Task HandleAsync(ChargesSettled e, CancellationToken ct)
    {
        foreach (var id in e.ServiceOrderIds) (await orders.GetAsync(id, "chỉ định", ct)).MarkPaid();
        foreach (var id in e.PrescriptionIds) (await prescriptions.GetAsync(id, "đơn thuốc", ct)).MarkPaid();
    }

    public async Task HandleAsync(PrescriptionDispensed e, CancellationToken ct) =>
        (await prescriptions.GetAsync(e.PrescriptionId, "đơn thuốc", ct)).MarkDispensed();

    public async Task HandleAsync(DispenseOrderCancelled e, CancellationToken ct) =>
        (await prescriptions.GetAsync(e.PrescriptionId, "đơn thuốc", ct)).MarkCancelled(e.Reason);
}

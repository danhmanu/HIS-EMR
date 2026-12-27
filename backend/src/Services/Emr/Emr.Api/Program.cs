using Emr.Application;
using Emr.Domain;
using Emr.Infrastructure;
using His.Application;
using His.Contracts;
using His.Infrastructure;
using His.Web;

var builder = WebApplication.CreateBuilder(args);
builder.AddLocalConfig();
builder.AddHisWeb();
builder.Services.AddHisDatabase<EmrDbContext>(builder.Configuration, "his_emr");
builder.Services.AddHisMessaging(builder.Configuration);
builder.Services.AddHandlersFrom(typeof(IEmrQueries).Assembly);
builder.Services.AddImplementationsFrom(typeof(EmrDbContext).Assembly, typeof(IEmrQueries).Assembly);
// Đăng ký sau AddImplementationsFrom để client có địa chỉ, khóa và thời gian chờ này được dùng.
builder.Services.AddHttpClient<IPharmacyStock, PharmacyStockClient>(c =>
{
    c.BaseAddress = new Uri(builder.Configuration["Services:Pha"] ?? throw new InvalidOperationException("Thiếu cấu hình Services:Pha."));
    c.DefaultRequestHeaders.Add("X-Internal-Key", builder.Configuration["EventBus:InternalKey"]);
    c.Timeout = TimeSpan.FromSeconds(5);
}).ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(1) });

var app = builder.Build();
await app.MigrateInDevelopmentAsync<EmrDbContext>(sp => EmrSeed.RunAsync(sp.GetRequiredService<EmrDbContext>()));
app.UseHisWeb();
app.MapEventEndpoint();

string[] clinical = [Roles.Doctor, Roles.Nurse];
var api = app.MapGroup("/api/emr");

api.MapGet("/catalogs", (IEmrQueries q, CancellationToken ct) => q.CatalogsAsync(ct));
api.MapGet("/icd10", (string? search, IEmrQueries q, CancellationToken ct) => q.SearchIcdAsync(search, ct));
api.MapGet("/drugs", (string? search, IEmrQueries q, CancellationToken ct) => q.SearchDrugsAsync(search, ct));

var patients = api.MapGroup("/patients").ForRoles(Roles.Receptionist, Roles.Doctor, Roles.Nurse);
patients.MapGet("/", (string? search, IEmrQueries q, CancellationToken ct) => q.SearchPatientsAsync(search, ct));
patients.MapGet("/{id:guid}", (Guid id, IDispatcher d, CancellationToken ct) => d.SendAsync(new GetPatient(id), ct));
patients.MapPost("/", async (PatientInput input, IDispatcher d, CancellationToken ct) => Created(await d.SendAsync(new CreatePatient(input), ct)))
    .ForRoles(Roles.Receptionist);
patients.MapPut("/{id:guid}", async (Guid id, PatientInput input, IDispatcher d, CancellationToken ct) => Ok(await d.SendAsync(new UpdatePatient(id, input), ct)));

var encounters = api.MapGroup("/encounters").ForRoles(Roles.Receptionist, Roles.Doctor, Roles.Nurse);
encounters.MapGet("/", ([AsParameters] EncounterFilter filter, IEmrQueries q, CancellationToken ct) => q.EncountersAsync(filter, ct));
encounters.MapPost("/", async (RegisterEncounter command, IDispatcher d, CancellationToken ct) => Created(await d.SendAsync(command, ct)))
    .ForRoles(Roles.Receptionist);
encounters.MapPost("/{id:guid}/cancel", async (Guid id, IDispatcher d, CancellationToken ct) => Ok(await d.SendAsync(new CancelEncounter(id), ct)));

// Nội dung bệnh án chỉ bác sĩ và điều dưỡng được xem; tiếp đón chỉ thấy danh sách.
encounters.MapGet("/{id:guid}", (Guid id, IDispatcher d, CancellationToken ct) => d.SendAsync(new GetEncounter(id), ct)).ForRoles(clinical);
encounters.MapPut("/{id:guid}/vitals", async (Guid id, VitalsInput input, IDispatcher d, CancellationToken ct) => Ok(await d.SendAsync(new RecordVitals(id, input), ct)))
    .ForRoles(clinical);

encounters.MapPost("/{id:guid}/start", async (Guid id, IDispatcher d, CancellationToken ct) => Ok(await d.SendAsync(new StartEncounter(id), ct))).ForRoles(Roles.Doctor);
encounters.MapPut("/{id:guid}/examination", async (Guid id, ExaminationInput input, IDispatcher d, CancellationToken ct) =>
    Ok(await d.SendAsync(new RecordExamination(id, input), ct))).ForRoles(Roles.Doctor);
encounters.MapPost("/{id:guid}/orders", (Guid id, OrderServicesBody body, IDispatcher d, CancellationToken ct) =>
    d.SendAsync(new OrderServices(id, body.ServiceCodes), ct)).ForRoles(Roles.Doctor);
encounters.MapPost("/{id:guid}/prescriptions", async (Guid id, PrescribeInput input, IDispatcher d, CancellationToken ct) =>
    Created(await d.SendAsync(new Prescribe(id, input), ct))).ForRoles(Roles.Doctor);
encounters.MapPost("/{id:guid}/sign", async (Guid id, IDispatcher d, CancellationToken ct) => Ok(await d.SendAsync(new SignEncounter(id), ct))).ForRoles(Roles.Doctor);
encounters.MapPost("/{id:guid}/addenda", async (Guid id, AddendumBody body, IDispatcher d, CancellationToken ct) =>
    Ok(await d.SendAsync(new AddAddendum(id, body.Content), ct))).ForRoles(Roles.Doctor);
encounters.MapGet("/{id:guid}/access-log", (Guid id, IEmrQueries q, CancellationToken ct) => q.AccessLogAsync(id, ct)).ForRoles(Roles.Admin);

var orders = api.MapGroup("/service-orders");
orders.MapGet("/", (ServiceOrderStatus? status, IEmrQueries q, CancellationToken ct) => q.WorklistAsync(status, ct)).ForRoles(Roles.Technician, Roles.Doctor);
orders.MapPost("/{id:guid}/result", async (Guid id, ResultBody body, IDispatcher d, CancellationToken ct) =>
    Ok(await d.SendAsync(new CompleteServiceOrder(id, body.Result, body.Conclusion), ct))).ForRoles(Roles.Technician);
orders.MapPost("/{id:guid}/cancel", async (Guid id, IDispatcher d, CancellationToken ct) => Ok(await d.SendAsync(new CancelServiceOrder(id), ct))).ForRoles(Roles.Doctor);

app.Run();

static IResult Created(Guid id) => Results.Json(new { id }, statusCode: 201);
static IResult Ok(Guid id) => Results.Ok(new { id });

internal sealed record OrderServicesBody(IReadOnlyList<string>? ServiceCodes);
internal sealed record AddendumBody(string? Content);
internal sealed record ResultBody(string? Result, string? Conclusion);

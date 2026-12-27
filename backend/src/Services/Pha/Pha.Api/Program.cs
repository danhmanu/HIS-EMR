using His.Application;
using His.Contracts;
using His.Infrastructure;
using His.Web;
using Pha.Application;
using Pha.Domain;
using Pha.Infrastructure;

var builder = WebApplication.CreateBuilder(args);
builder.AddLocalConfig();
builder.AddHisWeb();
builder.Services.AddHisDatabase<PhaDbContext>(builder.Configuration, "his_pha");
builder.Services.AddHisMessaging(builder.Configuration);
builder.Services.AddHandlersFrom(typeof(IPhaQueries).Assembly);
builder.Services.AddHostedService<ExpiredHoldCleaner>();
builder.Services.AddImplementationsFrom(typeof(PhaDbContext).Assembly, typeof(IPhaQueries).Assembly);

var app = builder.Build();
await app.MigrateInDevelopmentAsync<PhaDbContext>(sp => PhaSeed.RunAsync(sp.GetRequiredService<PhaDbContext>()));
app.UseHisWeb();
app.MapEventEndpoint();

// EMR gọi đồng bộ trước khi lưu đơn: giữ được thuốc thì đơn mới được lưu.
var holds = app.MapInternalGroup().MapGroup("/stock-holds");
var holdFor = TimeSpan.FromSeconds(app.Configuration.GetValue("StockHold:Seconds", 120));
holds.MapPost("/", async (HoldInput input, IServiceScopeFactory scopes, CancellationToken ct) =>
    Ok(await scopes.SendWithRetryAsync(new HoldStock(input, DateTime.UtcNow.Add(holdFor)), ct)));
holds.MapDelete("/{id:guid}", async (Guid id, IServiceScopeFactory scopes, CancellationToken ct) => Ok(await scopes.SendWithRetryAsync(new ReleaseHold(id), ct)));

// Bác sĩ chỉ được xem số còn có thể kê, không xem kho.
app.MapGet("/api/pha/availability", (string[] codes, IPhaQueries q, CancellationToken ct) => q.AvailabilityAsync(codes, ct)).ForRoles(Roles.Doctor, Roles.Pharmacist);

var api = app.MapGroup("/api/pha").ForRoles(Roles.Pharmacist);

api.MapGet("/drugs", (string? search, IPhaQueries q, CancellationToken ct) => q.DrugsAsync(search, ct));
api.MapPost("/drugs", async (DrugInput input, IDispatcher d, CancellationToken ct) => Results.Json(new { id = await d.SendAsync(new CreateDrug(input), ct) }, statusCode: 201));
api.MapPut("/drugs/{id:guid}", async (Guid id, DrugInput input, IDispatcher d, CancellationToken ct) => Ok(await d.SendAsync(new UpdateDrug(id, input), ct)));
api.MapPost("/drugs/{id:guid}/receipts", async (Guid id, ReceiptInput input, IDispatcher d, CancellationToken ct) => Ok(await d.SendAsync(new ReceiveStock(id, input), ct)));
api.MapGet("/drugs/{id:guid}/movements", (Guid id, IPhaQueries q, CancellationToken ct) => q.MovementsAsync(id, ct));

api.MapGet("/dispense-orders", (DispenseStatus? status, IPhaQueries q, CancellationToken ct) => q.DispenseOrdersAsync(status, ct));
api.MapPost("/dispense-orders/{id:guid}/allocate", async (Guid id, IDispatcher d, CancellationToken ct) => Ok(await d.SendAsync(new AllocateOrder(id), ct)));
api.MapPost("/dispense-orders/{id:guid}/dispense", async (Guid id, IDispatcher d, CancellationToken ct) => Ok(await d.SendAsync(new DispenseOrderCommand(id), ct)));
api.MapPost("/dispense-orders/{id:guid}/cancel", async (Guid id, CancelBody body, IDispatcher d, CancellationToken ct) => Ok(await d.SendAsync(new CancelDispenseOrder(id, body.Reason), ct)));

app.Run();

static IResult Ok(Guid id) => Results.Ok(new { id });

internal sealed record CancelBody(string? Reason);

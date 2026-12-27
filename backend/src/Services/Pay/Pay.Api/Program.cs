using His.Application;
using His.Contracts;
using His.Infrastructure;
using His.SharedKernel;
using His.Web;
using Pay.Application;
using Pay.Infrastructure;

var builder = WebApplication.CreateBuilder(args);
builder.AddLocalConfig();
builder.AddHisWeb();
builder.Services.AddHisDatabase<PayDbContext>(builder.Configuration, "his_pay");
builder.Services.AddHisMessaging(builder.Configuration);
builder.Services.AddHandlersFrom(typeof(IPayQueries).Assembly);
builder.Services.AddImplementationsFrom(typeof(PayDbContext).Assembly, typeof(IPayQueries).Assembly);

var app = builder.Build();
await app.MigrateInDevelopmentAsync<PayDbContext>(sp => PaySeed.RunAsync(sp.GetRequiredService<PayDbContext>()));
app.UseHisWeb();
app.MapEventEndpoint();

var api = app.MapGroup("/api/pay").ForRoles(Roles.Cashier);

api.MapGet("/accounts", (string? search, bool? onlyDue, IPayQueries q, CancellationToken ct) => q.AccountsAsync(new AccountFilter(search, onlyDue ?? false), ct));
api.MapGet("/accounts/{id:guid}", async (Guid id, IPayQueries q, CancellationToken ct) => await q.AccountAsync(id, ct) ?? throw new NotFoundException("hồ sơ viện phí"));
api.MapPost("/accounts/{id:guid}/payments", async (Guid id, PaymentInput input, IDispatcher d, CancellationToken ct) =>
    Results.Json(new { code = await d.SendAsync(new CollectPayment(id, input), ct) }, statusCode: 201));
api.MapPost("/accounts/{id:guid}/refunds", async (Guid id, PaymentInput input, IDispatcher d, CancellationToken ct) =>
    Results.Json(new { code = await d.SendAsync(new RefundPayment(id, input), ct) }, statusCode: 201));
api.MapGet("/reports/daily", (DateOnly date, IPayQueries q, CancellationToken ct) => q.DailyReportAsync(date, ct));
api.MapGet("/prices", (IPayQueries q, CancellationToken ct) => q.PricesAsync(ct));
api.MapPut("/prices/{code}", async (string code, PriceInput input, IDispatcher d, CancellationToken ct) =>
    Results.Ok(new { code = await d.SendAsync(new SetServicePrice(code, input), ct) })).ForRoles(Roles.Admin);

app.Run();

using His.Gateway;
using His.Web;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
builder.AddLocalConfig();
builder.AddHisWeb();
var mysql = builder.Configuration.GetConnectionString("MySql") ?? throw new InvalidOperationException("Thiếu cấu hình ConnectionStrings:MySql.");
builder.Services.AddDbContext<AuthDbContext>(o =>
    o.UseMySql($"{mysql.TrimEnd(';')};Database=his_auth", new MySqlServerVersion(new Version(8, 0, 27))));
builder.Services.AddReverseProxy().LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"));

var app = builder.Build();
await app.MigrateInDevelopmentAsync<AuthDbContext>(AuthEndpoints.SeedAsync);
app.UseHisWeb();
app.MapAuth();
app.MapReverseProxy();
app.Run();

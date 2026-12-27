using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using His.Application;
using His.Infrastructure;
using His.SharedKernel;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;

namespace His.Web;

public static class JwtSettings
{
    public const string Issuer = "his-gateway";
    public const string Audience = "his";

    public static SymmetricSecurityKey SigningKey(IConfiguration config)
    {
        var key = config["Jwt:Key"];
        if (string.IsNullOrEmpty(key) || Encoding.UTF8.GetByteCount(key) < 32)
            throw new InvalidOperationException("Jwt:Key phải có ít nhất 32 byte. Đặt qua config/local.json hoặc biến môi trường Jwt__Key.");
        return new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key));
    }
}

internal sealed class CurrentUser(IHttpContextAccessor http) : ICurrentUser
{
    private ClaimsPrincipal? User => http.HttpContext?.User;
    public string UserName => User?.FindFirstValue("sub") ?? "system";
    public string FullName => User?.FindFirstValue("name") ?? "Hệ thống";
}

public static class WebDefaults
{
    /// <summary>
    /// Khi phát triển, nạp thêm backend/config/local.json (không đưa vào git) chứa kết nối và khóa bí mật.
    /// Môi trường thật dùng biến môi trường hoặc kho bí mật.
    /// </summary>
    public static void AddLocalConfig(this WebApplicationBuilder builder)
    {
        if (!builder.Environment.IsDevelopment()) return;
        for (var dir = new DirectoryInfo(builder.Environment.ContentRootPath); dir is not null; dir = dir.Parent)
        {
            var file = Path.Combine(dir.FullName, "config", "local.json");
            if (!File.Exists(file)) continue;
            builder.Configuration.AddJsonFile(file, optional: false);
            builder.Configuration.AddEnvironmentVariables();
            return;
        }
    }

    public static void AddHisWeb(this WebApplicationBuilder builder)
    {
        var services = builder.Services;
        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUser, CurrentUser>();
        services.AddProblemDetails();
        services.AddExceptionHandler<ExceptionMapper>();
        services.AddOpenApi();
        services.AddHealthChecks();
        services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o =>
        {
            o.MapInboundClaims = false;
            o.TokenValidationParameters = new TokenValidationParameters
            {
                ValidIssuer = JwtSettings.Issuer,
                ValidAudience = JwtSettings.Audience,
                IssuerSigningKey = JwtSettings.SigningKey(builder.Configuration),
                RoleClaimType = "role",
                NameClaimType = "sub",
                ClockSkew = TimeSpan.FromSeconds(30),
            };
        });
        // Mặc định mọi endpoint đều phải đăng nhập; endpoint công khai phải khai báo AllowAnonymous.
        services.AddAuthorizationBuilder().SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
    }

    public static void UseHisWeb(this WebApplication app)
    {
        app.UseExceptionHandler();
        app.UseStatusCodePages();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapHealthChecks("/health").AllowAnonymous();
        if (app.Environment.IsDevelopment()) app.MapOpenApi().AllowAnonymous();
    }

    /// <summary>Điểm nhận event nội bộ; Gateway không định tuyến tới đường dẫn này.</summary>
    public static void MapEventEndpoint(this WebApplication app)
    {
        app.MapInternalGroup().MapPost("/events", async (EventEnvelope envelope, EventReceiver receiver, CancellationToken ct) =>
        {
            await receiver.ReceiveAsync(envelope, ct);
            return Results.NoContent();
        });
    }

    /// <summary>Nhóm /internal chỉ dành cho service khác, xác thực bằng khóa nội bộ thay cho JWT của người dùng.</summary>
    public static RouteGroupBuilder MapInternalGroup(this WebApplication app)
    {
        var key = Encoding.UTF8.GetBytes(app.Configuration["EventBus:InternalKey"]
            ?? throw new InvalidOperationException("Thiếu cấu hình EventBus:InternalKey."));
        var group = app.MapGroup("/internal").AllowAnonymous().ExcludeFromDescription();
        group.AddEndpointFilter(async (context, next) =>
        {
            var given = Encoding.UTF8.GetBytes(context.HttpContext.Request.Headers["X-Internal-Key"].ToString());
            return CryptographicOperations.FixedTimeEquals(given, key) ? await next(context) : Results.Unauthorized();
        });
        return group;
    }

    /// <summary>
    /// Chạy lại use case trong scope mới khi va chạm với giao dịch khác. Chỉ dùng cho thao tác hệ thống
    /// gọi lại được an toàn; thao tác do người dùng bấm phải báo xung đột để họ xem lại dữ liệu.
    /// </summary>
    public static async Task<TResult> SendWithRetryAsync<TResult>(this IServiceScopeFactory scopes, IRequest<TResult> request, CancellationToken ct)
    {
        const int maxAttempts = 15;
        for (var attempt = 1; ; attempt++)
        {
            await using var scope = scopes.CreateAsyncScope();
            try
            {
                return await scope.ServiceProvider.GetRequiredService<IDispatcher>().SendAsync(request, ct);
            }
            catch (Exception ex) when (attempt < maxAttempts && IsContention(ex))
            {
                await Task.Delay(Random.Shared.Next(5, 20 * attempt), ct);
            }
        }
    }

    private static bool IsContention(Exception ex) => ex is DbUpdateConcurrencyException
        || (ex as MySqlConnector.MySqlException ?? ex.InnerException as MySqlConnector.MySqlException)?.ErrorCode
            is MySqlConnector.MySqlErrorCode.LockDeadlock or MySqlConnector.MySqlErrorCode.LockWaitTimeout;

    /// <summary>Cho phép các vai trò nêu ra; Admin luôn được phép.</summary>
    public static TBuilder ForRoles<TBuilder>(this TBuilder builder, params string[] roles) where TBuilder : IEndpointConventionBuilder =>
        builder.RequireAuthorization(p => p.RequireRole([.. roles, Contracts.Roles.Admin]));

    /// <summary>Khi phát triển: tự tạo CSDL và chạy migration. Môi trường thật chạy migration ở bước triển khai.</summary>
    public static async Task MigrateInDevelopmentAsync<TContext>(this WebApplication app, Func<IServiceProvider, Task>? seed = null)
        where TContext : DbContext
    {
        if (!app.Environment.IsDevelopment()) return;
        await using var scope = app.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<TContext>().Database.MigrateAsync();
        if (seed is not null) await seed(scope.ServiceProvider);
    }
}

internal sealed class ExceptionMapper(IProblemDetailsService problems, ILogger<ExceptionMapper> log) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext http, Exception ex, CancellationToken ct)
    {
        var (status, title) = ex switch
        {
            NotFoundException => (404, ex.Message),
            DomainException => (422, ex.Message),
            ServiceUnavailableException => (503, ex.Message),
            DbUpdateConcurrencyException => (409, "Dữ liệu vừa được người khác thay đổi. Hãy tải lại rồi thử lại."),
            DbUpdateException { InnerException: MySqlConnector.MySqlException { ErrorCode: MySqlConnector.MySqlErrorCode.DuplicateKeyEntry } }
                => (409, "Dữ liệu bị trùng với bản ghi đã có."),
            BadHttpRequestException bad => (bad.StatusCode, "Dữ liệu gửi lên không hợp lệ."),
            _ => (500, "Lỗi hệ thống. Vui lòng thử lại hoặc báo quản trị."),
        };
        if (status == 500) log.LogError(ex, "Lỗi chưa xử lý tại {Path}", http.Request.Path);
        http.Response.StatusCode = status;
        return await problems.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = http,
            ProblemDetails = { Status = status, Title = title },
        });
    }
}

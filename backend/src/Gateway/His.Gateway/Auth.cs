using System.Security.Claims;
using His.Contracts;
using His.SharedKernel;
using His.Web;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace His.Gateway;

public sealed class UserAccount
{
    private const int MaxFailures = 5;
    private static readonly PasswordHasher<UserAccount> Hasher = new();

    public Guid Id { get; private set; } = Guid.CreateVersion7();
    public string UserName { get; private set; } = "";
    public string FullName { get; private set; } = "";
    public string Role { get; private set; } = "";
    public string PasswordHash { get; private set; } = "";
    public bool IsActive { get; private set; } = true;
    public int FailedCount { get; private set; }
    public DateTime? LockedUntil { get; private set; }

    private UserAccount() { }

    public UserAccount(string? userName, string? fullName, string? role, string? password)
    {
        UserName = Guard.Required(userName, "Tên đăng nhập", 50).ToLowerInvariant();
        FullName = Guard.Required(fullName, "Họ tên", 150);
        Guard.Against(!AllRoles.Contains(role), "Vai trò không hợp lệ.");
        Role = role!;
        SetPassword(password);
    }

    public static readonly string[] AllRoles =
        [Roles.Admin, Roles.Receptionist, Roles.Nurse, Roles.Doctor, Roles.Technician, Roles.Pharmacist, Roles.Cashier];

    public void SetPassword(string? password)
    {
        Guard.Against(password is null || password.Length is < 8 or > 128, "Mật khẩu phải từ 8 đến 128 ký tự.");
        PasswordHash = Hasher.HashPassword(this, password!);
    }

    public bool TryLogin(string password)
    {
        if (!IsActive || LockedUntil > DateTime.UtcNow) return false;
        if (Hasher.VerifyHashedPassword(this, PasswordHash, password) == PasswordVerificationResult.Failed)
        {
            if (++FailedCount >= MaxFailures) (FailedCount, LockedUntil) = (0, DateTime.UtcNow.AddMinutes(15));
            return false;
        }
        (FailedCount, LockedUntil) = (0, null);
        return true;
    }
}

public sealed class AuthDbContext(DbContextOptions<AuthDbContext> options) : DbContext(options)
{
    public DbSet<UserAccount> Users => Set<UserAccount>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.UseCollation("utf8mb4_0900_ai_ci");
        b.Entity<UserAccount>(e =>
        {
            e.ToTable("users");
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.UserName).HasMaxLength(50);
            e.HasIndex(x => x.UserName).IsUnique();
            e.Property(x => x.FullName).HasMaxLength(150);
            e.Property(x => x.Role).HasMaxLength(30);
            e.Property(x => x.PasswordHash).HasMaxLength(300);
        });
    }
}

public static class AuthEndpoints
{
    private static readonly TimeSpan TokenLifetime = TimeSpan.FromHours(8);

    private sealed record LoginBody(string? UserName, string? Password);
    private sealed record PasswordBody(string? CurrentPassword, string? NewPassword);
    private sealed record UserBody(string? UserName, string? FullName, string? Role, string? Password);

    public static void MapAuth(this WebApplication app)
    {
        var auth = app.MapGroup("/api/auth");

        auth.MapPost("/login", async (LoginBody body, AuthDbContext db, IConfiguration config, CancellationToken ct) =>
        {
            var name = body.UserName?.Trim().ToLowerInvariant() ?? "";
            var user = await db.Users.FirstOrDefaultAsync(u => u.UserName == name, ct);
            var ok = user?.TryLogin(body.Password ?? "") ?? false;
            await db.SaveChangesAsync(ct);
            // Cùng một thông báo cho mọi lý do để không lộ tài khoản nào tồn tại.
            if (!ok) return Results.Problem(title: "Sai tài khoản, mật khẩu, hoặc tài khoản đang bị khóa.", statusCode: 401);

            var expires = DateTime.UtcNow.Add(TokenLifetime);
            var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
            {
                Issuer = JwtSettings.Issuer,
                Audience = JwtSettings.Audience,
                Expires = expires,
                Subject = new ClaimsIdentity([new("sub", user!.UserName), new("name", user.FullName), new("role", user.Role)]),
                SigningCredentials = new SigningCredentials(JwtSettings.SigningKey(config), SecurityAlgorithms.HmacSha256),
            });
            return Results.Ok(new { token, expiresAt = expires, user.UserName, user.FullName, user.Role });
        }).AllowAnonymous();

        auth.MapPost("/password", async (PasswordBody body, ClaimsPrincipal me, AuthDbContext db, CancellationToken ct) =>
        {
            var name = me.FindFirstValue("sub");
            var user = await db.Users.FirstAsync(u => u.UserName == name, ct);
            var ok = user.TryLogin(body.CurrentPassword ?? "");
            if (ok) user.SetPassword(body.NewPassword);
            await db.SaveChangesAsync(ct);
            return ok ? Results.NoContent() : throw new DomainException("Mật khẩu hiện tại không đúng.");
        });

        var users = auth.MapGroup("/users").ForRoles(Roles.Admin);
        users.MapGet("/", (AuthDbContext db, CancellationToken ct) =>
            db.Users.OrderBy(u => u.UserName).Select(u => new { u.UserName, u.FullName, u.Role, u.IsActive }).ToListAsync(ct));
        users.MapPost("/", async (UserBody body, AuthDbContext db, CancellationToken ct) =>
        {
            var user = new UserAccount(body.UserName, body.FullName, body.Role, body.Password);
            db.Users.Add(user);
            await db.SaveChangesAsync(ct);
            return Results.Json(new { user.UserName }, statusCode: 201);
        });
    }

    /// <summary>Mỗi vai trò một tài khoản demo; mật khẩu lấy từ Seed:DemoPassword trong config/local.json.</summary>
    public static async Task SeedAsync(IServiceProvider services)
    {
        var db = services.GetRequiredService<AuthDbContext>();
        if (services.GetRequiredService<IConfiguration>()["Seed:DemoPassword"] is not { Length: > 0 } password || await db.Users.AnyAsync()) return;
        db.Users.AddRange(
            new("admin", "Quản trị hệ thống", Roles.Admin, password), new("tiepdon", "Lê Thị Tiếp", Roles.Receptionist, password),
            new("dieuduong", "Phạm Thị Dưỡng", Roles.Nurse, password), new("bacsi", "BS. Trần Văn Khám", Roles.Doctor, password),
            new("ktv", "Ngô Văn Nghiệm", Roles.Technician, password), new("duocsi", "DS. Hoàng Thị Dược", Roles.Pharmacist, password),
            new("thungan", "Vũ Thị Ngân", Roles.Cashier, password));
        await db.SaveChangesAsync();
    }
}

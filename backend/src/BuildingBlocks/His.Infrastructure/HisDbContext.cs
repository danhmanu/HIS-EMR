using System.Text.Json;
using His.Application;
using His.Contracts;
using His.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Microsoft.Extensions.DependencyInjection;

namespace His.Infrastructure;

public sealed class OutboxMessage
{
    public long Id { get; init; }
    public Guid EventId { get; init; }
    public required string Type { get; init; }
    public required string Payload { get; init; }
    public DateTime CreatedAt { get; init; }
    public DateTime NextAttemptAt { get; set; }
    public DateTime? ProcessedAt { get; set; }
    public int Attempts { get; set; }
    public string? LastError { get; set; }
}

/// <summary>Dấu đã xử lý event; khóa chính chặn việc xử lý lặp khi event được gửi lại.</summary>
public sealed class InboxMessage
{
    public Guid EventId { get; init; }
    public required string Type { get; init; }
    public DateTime ReceivedAt { get; init; }
}

public sealed class CodeCounter
{
    public required string Prefix { get; init; }
    public long Value { get; init; }
}

/// <summary>DbContext nền: đồng thời là Unit of Work và outbox của service.</summary>
public abstract class HisDbContext(DbContextOptions options, IServiceProvider services)
    : DbContext(options), IUnitOfWork, IEventOutbox
{
    public DbSet<OutboxMessage> Outbox => Set<OutboxMessage>();
    public DbSet<InboxMessage> Inbox => Set<InboxMessage>();

    public void Enqueue(IntegrationEvent e)
    {
        var now = DateTime.UtcNow;
        Outbox.Add(new OutboxMessage
        {
            EventId = e.EventId,
            Type = e.GetType().Name,
            Payload = JsonSerializer.Serialize(e, e.GetType(), EventTypes.Json),
            CreatedAt = now,
            NextAttemptAt = now,
        });
    }

    public async Task CommitAsync(CancellationToken ct = default)
    {
        // Handler có thể làm phát sinh domain event mới nên lặp tới khi hết.
        while (true)
        {
            var events = ChangeTracker.Entries<AggregateRoot>().SelectMany(x => x.Entity.TakeDomainEvents()).ToList();
            if (events.Count == 0) break;
            foreach (var e in events)
            {
                var contract = typeof(IDomainEventHandler<>).MakeGenericType(e.GetType());
                foreach (var handler in services.GetServices(contract))
                    await HandlerInvoker.InvokeAsync(contract, handler, e, ct);
            }
        }
        await SaveChangesAsync(ct);
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder c)
    {
        c.Properties<DateTime>().HaveConversion<UtcConverter>();
        c.Properties<decimal>().HavePrecision(18, 2);
        c.Properties<Enum>().HaveConversion<string>().HaveMaxLength(30);
        c.Properties<string>().HaveMaxLength(200);
    }

    protected override void OnModelCreating(ModelBuilder b)
    {
        // Không phân biệt hoa thường và dấu: tìm "nguyen" ra "NGUYỄN".
        b.UseCollation("utf8mb4_0900_ai_ci");
        b.Entity<OutboxMessage>(e =>
        {
            e.ToTable("outbox_messages");
            e.Property(x => x.Payload).HasColumnType("longtext");
            e.Property(x => x.LastError).HasMaxLength(1000);
            e.HasIndex(x => new { x.ProcessedAt, x.NextAttemptAt });
        });
        b.Entity<InboxMessage>(e => { e.ToTable("inbox_messages"); e.HasKey(x => x.EventId); });
        b.Entity<CodeCounter>(e =>
        {
            e.ToTable("code_counters");
            e.HasKey(x => x.Prefix);
            e.Property(x => x.Prefix).HasMaxLength(10);
        });

        b.ApplyConfigurationsFromAssembly(GetType().Assembly);

        // Id do domain sinh. Nếu để EF tự sinh, thực thể con mới thêm vào aggregate đang được
        // theo dõi sẽ bị coi là đã tồn tại và bị UPDATE thay vì INSERT.
        foreach (var type in b.Model.GetEntityTypes().Where(t => typeof(Entity).IsAssignableFrom(t.ClrType)))
        {
            b.Entity(type.ClrType).Property(nameof(Entity.Id)).ValueGeneratedNever();
            if (typeof(AggregateRoot).IsAssignableFrom(type.ClrType))
            {
                b.Entity(type.ClrType).Ignore(nameof(AggregateRoot.DomainEvents));
                b.Entity(type.ClrType).Property(nameof(AggregateRoot.Version)).IsConcurrencyToken();
            }
        }
    }

    /// <summary>MySQL không lưu múi giờ: luôn ghi UTC và đánh dấu UTC khi đọc.</summary>
    private sealed class UtcConverter() : ValueConverter<DateTime, DateTime>(
        v => v.Kind == DateTimeKind.Local ? v.ToUniversalTime() : v,
        v => DateTime.SpecifyKind(v, DateTimeKind.Utc));
}

public abstract class Repository<T>(HisDbContext db) : IRepository<T> where T : AggregateRoot
{
    protected virtual IQueryable<T> Query => db.Set<T>();
    public void Add(T aggregate) => db.Add(aggregate);
    public Task<T?> FindAsync(Guid id, CancellationToken ct) => Query.FirstOrDefaultAsync(x => x.Id == id, ct);
}

/// <summary>MySQL không có SEQUENCE; bộ đếm nguyên tử dựa trên LAST_INSERT_ID(expr).</summary>
internal sealed class CodeGenerator(HisDbContext db) : ICodeGenerator
{
    public async Task<string> NextAsync(string prefix, CancellationToken ct)
    {
        // LAST_INSERT_ID gắn với kết nối, nên phải giữ cùng một kết nối cho hai câu lệnh.
        await db.Database.OpenConnectionAsync(ct);
        try
        {
            await db.Database.ExecuteSqlAsync(
                $"INSERT INTO code_counters (Prefix, Value) VALUES ({prefix}, LAST_INSERT_ID(1)) ON DUPLICATE KEY UPDATE Value = LAST_INSERT_ID(Value + 1)", ct);
            var value = (await db.Database.SqlQueryRaw<long>("SELECT CAST(LAST_INSERT_ID() AS SIGNED) AS Value").ToListAsync(ct))[0];
            return $"{prefix}{value:D8}";
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }
}

public static class EntityTypeBuilderExtensions
{
    /// <summary>Lưu một danh sách giá trị nhỏ thành cột JSON. Danh sách phải được thay mới, không sửa tại chỗ.</summary>
    public static PropertyBuilder<List<TItem>> AsJsonList<TItem>(this PropertyBuilder<List<TItem>> p)
    {
        p.HasConversion(
            v => JsonSerializer.Serialize(v, EventTypes.Json),
            s => JsonSerializer.Deserialize<List<TItem>>(s, EventTypes.Json)!,
            new Microsoft.EntityFrameworkCore.ChangeTracking.ValueComparer<List<TItem>>(
                (a, b) => a!.SequenceEqual(b!),
                v => v.Aggregate(0, (h, x) => HashCode.Combine(h, x)),
                v => v.ToList()));
        p.HasColumnType("json");
        return p;
    }

    /// <summary>Ánh xạ tập thực thể con qua backing field, xóa theo aggregate gốc.</summary>
    public static void OwnsChildren<TRoot, TChild>(this EntityTypeBuilder<TRoot> e,
        System.Linq.Expressions.Expression<Func<TRoot, IEnumerable<TChild>?>> nav, string foreignKey)
        where TRoot : class where TChild : class
    {
        e.HasMany(nav).WithOne().HasForeignKey(foreignKey).IsRequired().OnDelete(DeleteBehavior.Cascade);
        e.Navigation(nav!).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

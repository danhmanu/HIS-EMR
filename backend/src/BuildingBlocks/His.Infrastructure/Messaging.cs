using System.Net.Http.Json;
using System.Reflection;
using System.Text;
using System.Text.Json;
using His.Application;
using His.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace His.Infrastructure;

public static class EventTypes
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static readonly Dictionary<string, Type> ByName = typeof(IntegrationEvent).Assembly.GetTypes()
        .Where(t => t is { IsAbstract: false } && t.IsSubclassOf(typeof(IntegrationEvent)))
        .ToDictionary(t => t.Name);

    public static Type? Find(string name) => ByName.GetValueOrDefault(name);
    public static IEnumerable<Type> All => ByName.Values;
}

internal static class HandlerInvoker
{
    /// <summary>Gọi handler với kiểu event chỉ biết lúc chạy, giữ nguyên exception gốc.</summary>
    public static Task InvokeAsync(Type contract, object? handler, object e, CancellationToken ct) =>
        (Task)contract.GetMethod("HandleAsync")!.Invoke(handler, BindingFlags.DoNotWrapExceptions, null, [e, ct], null)!;
}

public sealed record EventEnvelope(string Type, string Payload);

/// <summary>Gửi event đi. Ném lỗi nếu chưa chắc bên nhận đã có event; outbox sẽ gửi lại.</summary>
public interface IEventTransport
{
    Task PublishAsync(EventEnvelope envelope, CancellationToken ct);
}

/// <summary>Nhận event đúng một lần về mặt hiệu lực: dấu inbox và thay đổi nghiệp vụ cùng một transaction.</summary>
public sealed class EventReceiver(HisDbContext db, IServiceProvider services, ILogger<EventReceiver> log)
{
    public async Task ReceiveAsync(EventEnvelope envelope, CancellationToken ct)
    {
        if (EventTypes.Find(envelope.Type) is not { } type) return;
        var contract = typeof(IIntegrationEventHandler<>).MakeGenericType(type);
        var handlers = services.GetServices(contract).ToList();
        if (handlers.Count == 0) return;

        var e = (IntegrationEvent)JsonSerializer.Deserialize(envelope.Payload, type, EventTypes.Json)!;
        if (await db.Inbox.AnyAsync(x => x.EventId == e.EventId, ct)) return;

        db.Inbox.Add(new InboxMessage { EventId = e.EventId, Type = envelope.Type, ReceivedAt = DateTime.UtcNow });
        foreach (var handler in handlers)
            await HandlerInvoker.InvokeAsync(contract, handler, e, ct);
        await db.CommitAsync(ct);
        log.LogInformation("Đã xử lý {EventType} {EventId}", envelope.Type, e.EventId);
    }
}

/// <summary>Đọc outbox và gửi event. SKIP LOCKED cho phép chạy nhiều bản của cùng một service.</summary>
internal sealed class OutboxDispatcher(IServiceScopeFactory scopes, IEventTransport transport, ILogger<OutboxDispatcher> log)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(500));
        while (await timer.WaitForNextTickAsync(ct))
        {
            try
            {
                while (await DispatchBatchAsync(ct) > 0) { }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                log.LogError(ex, "Lỗi khi đọc outbox");
            }
        }
    }

    private async Task<int> DispatchBatchAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<HisDbContext>();
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted, ct);
        var now = DateTime.UtcNow;
        var batch = await db.Outbox.FromSql(
            $"SELECT * FROM outbox_messages WHERE ProcessedAt IS NULL AND NextAttemptAt <= {now} ORDER BY Id LIMIT 20 FOR UPDATE SKIP LOCKED")
            .ToListAsync(ct);
        foreach (var m in batch)
        {
            m.Attempts++;
            try
            {
                await transport.PublishAsync(new EventEnvelope(m.Type, m.Payload), ct);
                m.ProcessedAt = DateTime.UtcNow;
                m.LastError = null;
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                // Giãn dần 1s, 2s, 4s... tối đa 5 phút. Không bỏ event: mất event nghĩa là mất viện phí hoặc đơn thuốc.
                m.NextAttemptAt = DateTime.UtcNow.AddSeconds(Math.Min(300, Math.Pow(2, Math.Min(m.Attempts - 1, 9))));
                m.LastError = ex.Message.Length > 1000 ? ex.Message[..1000] : ex.Message;
                log.LogWarning("Gửi {EventType} {EventId} lỗi lần {Attempts}: {Error}", m.Type, m.EventId, m.Attempts, ex.Message);
            }
        }
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return batch.Count;
    }
}

/// <summary>Gửi event qua HTTP nội bộ tới từng service. Dùng khi không có message broker.</summary>
internal sealed class HttpEventTransport(IHttpClientFactory http, IConfiguration config) : IEventTransport
{
    public const string KeyHeader = "X-Internal-Key";
    public const string Path = "/internal/events";

    private readonly string[] _subscribers = config.GetSection("EventBus:Subscribers").Get<string[]>() ?? [];
    private readonly string _key = config["EventBus:InternalKey"]
        ?? throw new InvalidOperationException("Thiếu cấu hình EventBus:InternalKey.");

    public async Task PublishAsync(EventEnvelope envelope, CancellationToken ct)
    {
        var client = http.CreateClient(nameof(HttpEventTransport));
        List<string> errors = [];
        foreach (var url in _subscribers)
        {
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, url.TrimEnd('/') + Path);
                request.Headers.Add(KeyHeader, _key);
                request.Content = JsonContent.Create(envelope);
                using var response = await client.SendAsync(request, ct);
                if (!response.IsSuccessStatusCode)
                    errors.Add($"{url}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync(ct)}");
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                errors.Add($"{url}: {ex.Message}");
            }
        }
        // Service đã nhận sẽ bỏ qua lần gửi lại nhờ inbox.
        if (errors.Count > 0) throw new InvalidOperationException(string.Join(" | ", errors));
    }
}

/// <summary>Gửi và nhận event qua RabbitMQ: một exchange chung, mỗi service một quorum queue kèm dead-letter queue.</summary>
internal sealed class RabbitMqTransport(IConfiguration config, IServiceScopeFactory scopes, IHostEnvironment env, ILogger<RabbitMqTransport> log)
    : BackgroundService, IEventTransport
{
    private const string Exchange = "his.events";
    private const string DeadLetterExchange = "his.events.dead";
    private readonly SemaphoreSlim _gate = new(1, 1);
    private IConnection? _connection;
    private IChannel? _publisher;

    public async Task PublishAsync(EventEnvelope envelope, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            if (_publisher is not { IsOpen: true })
            {
                _publisher = await (await ConnectAsync(ct)).CreateChannelAsync(
                    new CreateChannelOptions(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true), ct);
                await _publisher.ExchangeDeclareAsync(Exchange, ExchangeType.Direct, durable: true, cancellationToken: ct);
            }
            await _publisher.BasicPublishAsync(Exchange, envelope.Type, mandatory: false,
                new BasicProperties { Persistent = true, Type = envelope.Type }, Encoding.UTF8.GetBytes(envelope.Payload), ct);
        }
        finally
        {
            _gate.Release();
        }
    }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await ConsumeAsync(ct);
                return;
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                log.LogWarning("Chưa kết nối được RabbitMQ, thử lại sau 5 giây: {Error}", ex.Message);
                await Task.Delay(5000, ct);
            }
        }
    }

    private async Task ConsumeAsync(CancellationToken ct)
    {
        IConnection connection;
        await _gate.WaitAsync(ct);
        try { connection = await ConnectAsync(ct); }
        finally { _gate.Release(); }

        var channel = await connection.CreateChannelAsync(cancellationToken: ct);
        var queue = env.ApplicationName.ToLowerInvariant();
        await channel.ExchangeDeclareAsync(Exchange, ExchangeType.Direct, durable: true, cancellationToken: ct);
        await channel.ExchangeDeclareAsync(DeadLetterExchange, ExchangeType.Fanout, durable: true, cancellationToken: ct);
        await channel.QueueDeclareAsync($"{queue}.dead", durable: true, exclusive: false, autoDelete: false, cancellationToken: ct);
        await channel.QueueBindAsync($"{queue}.dead", DeadLetterExchange, "", cancellationToken: ct);
        await channel.QueueDeclareAsync(queue, durable: true, exclusive: false, autoDelete: false, new Dictionary<string, object?>
        {
            ["x-queue-type"] = "quorum",
            ["x-delivery-limit"] = 30,
            ["x-dead-letter-exchange"] = DeadLetterExchange,
        }, cancellationToken: ct);

        await using (var scope = scopes.CreateAsyncScope())
            foreach (var type in EventTypes.All)
                if (scope.ServiceProvider.GetServices(typeof(IIntegrationEventHandler<>).MakeGenericType(type)).Any())
                    await channel.QueueBindAsync(queue, Exchange, type.Name, cancellationToken: ct);

        await channel.BasicQosAsync(0, 1, false, ct);
        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, d) =>
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<EventReceiver>()
                    .ReceiveAsync(new EventEnvelope(d.RoutingKey, Encoding.UTF8.GetString(d.Body.Span)), ct);
                await channel.BasicAckAsync(d.DeliveryTag, false, ct);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                log.LogWarning("Xử lý {EventType} lỗi, trả lại hàng đợi: {Error}", d.RoutingKey, ex.Message);
                await Task.Delay(1000, ct);
                await channel.BasicNackAsync(d.DeliveryTag, false, requeue: true, ct);
            }
        };
        await channel.BasicConsumeAsync(queue, autoAck: false, consumer, ct);
    }

    private async Task<IConnection> ConnectAsync(CancellationToken ct) =>
        _connection is { IsOpen: true } open ? open : _connection = await new ConnectionFactory
        {
            Uri = new Uri(config["EventBus:RabbitMq"] ?? throw new InvalidOperationException("Thiếu cấu hình EventBus:RabbitMq.")),
        }.CreateConnectionAsync(ct);
}

public static class InfrastructureRegistration
{
    /// <summary>Đăng ký DbContext, Unit of Work, outbox và kênh truyền event của một service.</summary>
    public static IServiceCollection AddHisDatabase<TContext>(this IServiceCollection services, IConfiguration config, string database)
        where TContext : HisDbContext
    {
        var server = config.GetConnectionString("MySql") ?? throw new InvalidOperationException("Thiếu cấu hình ConnectionStrings:MySql.");
        services.AddDbContext<TContext>(o => o.UseMySql(
            $"{server.TrimEnd(';')};Database={database}", new MySqlServerVersion(new Version(8, 0, 27))));
        services.AddScoped<HisDbContext>(sp => sp.GetRequiredService<TContext>());
        services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<TContext>());
        services.AddScoped<IEventOutbox>(sp => sp.GetRequiredService<TContext>());
        services.AddScoped<ICodeGenerator>(sp => new CodeGenerator(sp.GetRequiredService<TContext>()));
        return services;
    }

    public static IServiceCollection AddHisMessaging(this IServiceCollection services, IConfiguration config)
    {
        services.AddScoped<EventReceiver>();
        services.AddHostedService<OutboxDispatcher>();
        if (string.Equals(config["EventBus:Transport"], "RabbitMq", StringComparison.OrdinalIgnoreCase))
        {
            services.AddSingleton<RabbitMqTransport>();
            services.AddSingleton<IEventTransport>(sp => sp.GetRequiredService<RabbitMqTransport>());
            services.AddHostedService(sp => sp.GetRequiredService<RabbitMqTransport>());
        }
        else
        {
            services.AddHttpClient(nameof(HttpEventTransport), c => c.Timeout = TimeSpan.FromSeconds(10));
            services.AddSingleton<IEventTransport, HttpEventTransport>();
        }
        return services;
    }

    /// <summary>Đăng ký mọi repository và query service của assembly theo interface mà nó cài đặt.</summary>
    public static IServiceCollection AddImplementationsFrom(this IServiceCollection services, Assembly infrastructure, Assembly application)
    {
        foreach (var type in infrastructure.GetTypes().Where(t => t is { IsClass: true, IsAbstract: false }))
            foreach (var contract in type.GetInterfaces().Where(i => i.Assembly == application))
                services.AddScoped(contract, type);
        return services;
    }
}

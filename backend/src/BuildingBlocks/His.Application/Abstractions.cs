using His.Contracts;
using His.SharedKernel;

namespace His.Application;

/// <summary>
/// Ranh giới giao dịch của một use case: thay đổi trên các aggregate và các integration event
/// phát sinh (outbox) được ghi trong cùng một transaction, hoặc không ghi gì cả.
/// </summary>
public interface IUnitOfWork
{
    Task CommitAsync(CancellationToken ct = default);
}

public interface IRepository<T> where T : AggregateRoot
{
    void Add(T aggregate);
    Task<T?> FindAsync(Guid id, CancellationToken ct = default);
}

public static class RepositoryExtensions
{
    public static async Task<T> GetAsync<T>(this IRepository<T> repo, Guid id, string what, CancellationToken ct)
        where T : AggregateRoot =>
        await repo.FindAsync(id, ct) ?? throw new NotFoundException(what);
}

/// <summary>Đưa event vào outbox; event chỉ được gửi đi sau khi Unit of Work commit thành công.</summary>
public interface IEventOutbox
{
    void Enqueue(IntegrationEvent e);
}

/// <summary>Xử lý domain event trong cùng transaction, trước khi lưu. Không được tự commit.</summary>
public interface IDomainEventHandler<in T> where T : IDomainEvent
{
    Task HandleAsync(T e, CancellationToken ct);
}

/// <summary>Xử lý event từ service khác. Không được tự commit: bộ nhận event commit cùng dấu inbox.</summary>
public interface IIntegrationEventHandler<in T> where T : IntegrationEvent
{
    Task HandleAsync(T e, CancellationToken ct);
}

public interface ICurrentUser
{
    string UserName { get; }
    string FullName { get; }
}

/// <summary>Sinh mã nghiệp vụ tăng dần, ví dụ BN00000001. Có thể có khoảng trống nếu use case bị hủy.</summary>
public interface ICodeGenerator
{
    Task<string> NextAsync(string prefix, CancellationToken ct = default);
}

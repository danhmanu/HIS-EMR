namespace His.SharedKernel;

/// <summary>Vi phạm quy tắc nghiệp vụ. Tầng Web trả về HTTP 422.</summary>
public class DomainException(string message) : Exception(message);

/// <summary>Không tìm thấy đối tượng nghiệp vụ. Tầng Web trả về HTTP 404.</summary>
public sealed class NotFoundException(string what) : DomainException($"Không tìm thấy {what}.");

/// <summary>Service khác không trả lời nên chưa thể quyết định. Tầng Web trả về HTTP 503.</summary>
public sealed class ServiceUnavailableException(string message) : Exception(message);

public interface IDomainEvent;

public abstract class Entity
{
    public Guid Id { get; protected init; } = Guid.CreateVersion7();
}

/// <summary>
/// Gốc của một aggregate. <see cref="Version"/> là khóa lạc quan: mọi thay đổi trong aggregate, kể cả
/// ở thực thể con, phải gọi <see cref="Touch"/> để hai người sửa cùng lúc không ghi đè lên nhau.
/// </summary>
public abstract class AggregateRoot : Entity
{
    private readonly List<IDomainEvent> _events = [];

    public int Version { get; private set; }
    public IReadOnlyList<IDomainEvent> DomainEvents => _events;

    protected void Touch() => Version++;

    protected void Raise(IDomainEvent e) => _events.Add(e);

    public IReadOnlyList<IDomainEvent> TakeDomainEvents()
    {
        var taken = _events.ToArray();
        _events.Clear();
        return taken;
    }
}

public static class Guard
{
    public static string Required(string? value, string field, int maxLength = 200)
    {
        var text = value?.Trim();
        if (string.IsNullOrEmpty(text)) throw new DomainException($"{field} là bắt buộc.");
        if (text.Length > maxLength) throw new DomainException($"{field} không được dài quá {maxLength} ký tự.");
        return text;
    }

    public static string? Optional(string? value, string field, int maxLength = 200) =>
        string.IsNullOrWhiteSpace(value) ? null : Required(value, field, maxLength);

    public static int Positive(int value, string field) =>
        value > 0 ? value : throw new DomainException($"{field} phải lớn hơn 0.");

    public static void Against(bool violated, string message)
    {
        if (violated) throw new DomainException(message);
    }
}

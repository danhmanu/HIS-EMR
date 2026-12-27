using His.SharedKernel;

namespace Emr.Domain;

public enum ServiceCategory { Exam, Laboratory, Imaging, Procedure }

public sealed class Department
{
    public required string Code { get; init; }
    public required string Name { get; init; }
}

/// <summary>Danh mục dịch vụ kỹ thuật. Giá thuộc về service PAY.</summary>
public sealed class MedicalService
{
    public required string Code { get; init; }
    public required string Name { get; init; }
    public required ServiceCategory Category { get; init; }
}

public sealed class IcdCode
{
    public required string Code { get; init; }
    public required string Name { get; init; }
}

/// <summary>Bản sao chỉ đọc danh mục thuốc của PHA, cập nhật qua event DrugCatalogChanged.</summary>
public sealed class DrugReference
{
    public string Code { get; private set; } = "";
    public string Name { get; private set; } = "";
    public string ActiveIngredient { get; private set; } = "";
    public string Unit { get; private set; } = "";
    public bool IsActive { get; private set; }
    /// <summary>Thời điểm của event mới nhất đã áp dụng, để event cũ đến muộn không ghi đè.</summary>
    public DateTime AsOf { get; private set; }

    private DrugReference() { }
    public DrugReference(string code) => Code = Guard.Required(code, "Mã thuốc", 30);

    public void Apply(string name, string activeIngredient, string unit, bool isActive, DateTime asOf)
    {
        if (asOf <= AsOf) return;
        (Name, ActiveIngredient, Unit, IsActive, AsOf) = (name, activeIngredient, unit, isActive, asOf);
    }
}

/// <summary>Nhật ký truy cập bệnh án, chỉ thêm.</summary>
public sealed class AccessLog
{
    public long Id { get; private set; }
    public string UserName { get; private set; } = "";
    public string FullName { get; private set; } = "";
    public string Action { get; private set; } = "";
    public Guid SubjectId { get; private set; }
    public DateTime At { get; private set; }

    private AccessLog() { }
    public AccessLog(string userName, string fullName, string action, Guid subjectId) =>
        (UserName, FullName, Action, SubjectId, At) = (userName, fullName, action, subjectId, DateTime.UtcNow);
}

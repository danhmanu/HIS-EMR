using His.SharedKernel;

namespace Pha.Domain;

public sealed record DrugChangedEvent(Drug Drug) : IDomainEvent;

public enum StockMovementType { Receipt, Dispense }

public sealed record StockMovedEvent(
    Guid DrugId, string DrugCode, string LotNumber, StockMovementType Type, int Quantity, int BalanceAfter, string Reference) : IDomainEvent;

/// <summary>Phần số lượng của một dòng đơn được giữ ở một lô.</summary>
public sealed record BatchReservation(Guid BatchId, string LotNumber, DateOnly ExpiryDate, int Quantity);

public sealed class StockBatch : Entity
{
    public string LotNumber { get; private set; } = "";
    public DateOnly ExpiryDate { get; private set; }
    public int OnHand { get; internal set; }
    public int Reserved { get; internal set; }
    public int Available => OnHand - Reserved;

    private StockBatch() { }
    internal StockBatch(string lotNumber, DateOnly expiryDate) => (LotNumber, ExpiryDate) = (lotNumber, expiryDate);
}

/// <summary>Thuốc và các lô tồn kho. Bất biến: 0 &lt;= Reserved &lt;= OnHand ở mọi lô.</summary>
public sealed class Drug : AggregateRoot
{
    private readonly List<StockBatch> _batches = [];

    public string Code { get; private set; } = "";
    public string Name { get; private set; } = "";
    public string ActiveIngredient { get; private set; } = "";
    public string Unit { get; private set; } = "";
    public decimal UnitPrice { get; private set; }
    public bool InsuranceCovered { get; private set; }
    public int MinStock { get; private set; }
    public bool IsActive { get; private set; }
    public IReadOnlyList<StockBatch> Batches => _batches;

    private Drug() { }

    public static Drug Create(string? code, string? name, string? activeIngredient, string? unit, decimal unitPrice, bool insuranceCovered, int minStock)
    {
        var d = new Drug { Code = Guard.Required(code, "Mã thuốc", 30).ToUpperInvariant() };
        d.Update(name, activeIngredient, unit, unitPrice, insuranceCovered, minStock, true);
        return d;
    }

    public void Update(string? name, string? activeIngredient, string? unit, decimal unitPrice, bool insuranceCovered, int minStock, bool isActive)
    {
        Guard.Against(unitPrice <= 0 || unitPrice != decimal.Truncate(unitPrice), "Đơn giá phải là số nguyên đồng lớn hơn 0.");
        Guard.Against(minStock < 0, "Tồn tối thiểu không được âm.");
        Name = Guard.Required(name, "Tên thuốc");
        ActiveIngredient = Guard.Required(activeIngredient, "Hoạt chất");
        Unit = Guard.Required(unit, "Đơn vị tính", 30);
        (UnitPrice, InsuranceCovered, MinStock, IsActive) = (unitPrice, insuranceCovered, minStock, isActive);
        Touch();
        Raise(new DrugChangedEvent(this));
    }

    public int AvailableOn(DateOnly today) => _batches.Where(b => b.ExpiryDate > today).Sum(b => b.Available);

    public void Receive(string? lotNumber, DateOnly expiryDate, int quantity, DateOnly today, string? reference)
    {
        var lot = Guard.Required(lotNumber, "Số lô", 50).ToUpperInvariant();
        Guard.Positive(quantity, "Số lượng nhập");
        Guard.Against(expiryDate <= today, "Không nhập lô đã hết hạn.");
        var batch = _batches.FirstOrDefault(b => b.LotNumber == lot);
        Guard.Against(batch is not null && batch.ExpiryDate != expiryDate, $"Lô {lot} đã có với hạn dùng khác.");
        if (batch is null) _batches.Add(batch = new StockBatch(lot, expiryDate));
        batch.OnHand += quantity;
        Touch();
        Raise(new StockMovedEvent(Id, Code, lot, StockMovementType.Receipt, quantity, batch.OnHand, Guard.Optional(reference, "Chứng từ") ?? "Nhập kho"));
    }

    /// <summary>Giữ hàng theo FEFO (hết hạn trước xuất trước). Gọi sau khi đã kiểm tra <see cref="AvailableOn"/>.</summary>
    public IReadOnlyList<BatchReservation> Reserve(int quantity, DateOnly today)
    {
        Guard.Positive(quantity, "Số lượng");
        Guard.Against(AvailableOn(today) < quantity, $"Không đủ tồn kho {Name}.");
        List<BatchReservation> result = [];
        foreach (var batch in _batches.Where(b => b.ExpiryDate > today && b.Available > 0).OrderBy(b => b.ExpiryDate).ThenBy(b => b.LotNumber))
        {
            var take = Math.Min(batch.Available, quantity);
            batch.Reserved += take;
            quantity -= take;
            result.Add(new BatchReservation(batch.Id, batch.LotNumber, batch.ExpiryDate, take));
            if (quantity == 0) break;
        }
        Touch();
        return result;
    }

    public void Release(Guid batchId, int quantity)
    {
        var batch = Batch(batchId, quantity);
        batch.Reserved -= quantity;
        Touch();
    }

    public void Dispense(Guid batchId, int quantity, DateOnly today, string reference)
    {
        var batch = Batch(batchId, quantity);
        Guard.Against(batch.ExpiryDate <= today, $"Lô {batch.LotNumber} của {Name} đã hết hạn. Hãy phân bổ lại phiếu.");
        batch.Reserved -= quantity;
        batch.OnHand -= quantity;
        Touch();
        Raise(new StockMovedEvent(Id, Code, batch.LotNumber, StockMovementType.Dispense, -quantity, batch.OnHand, reference));
    }

    private StockBatch Batch(Guid id, int quantity)
    {
        var batch = _batches.FirstOrDefault(b => b.Id == id) ?? throw new NotFoundException("lô thuốc");
        Guard.Against(batch.Reserved < quantity, $"Lô {batch.LotNumber} không giữ đủ số lượng.");
        return batch;
    }
}

/// <summary>Dòng thẻ kho, chỉ thêm.</summary>
public sealed class StockMovement
{
    public long Id { get; private set; }
    public Guid DrugId { get; private set; }
    public string LotNumber { get; private set; } = "";
    public StockMovementType Type { get; private set; }
    public int Quantity { get; private set; }
    public int BalanceAfter { get; private set; }
    public string Reference { get; private set; } = "";
    public string UserName { get; private set; } = "";
    public DateTime At { get; private set; }

    private StockMovement() { }
    public StockMovement(StockMovedEvent e, string userName) =>
        (DrugId, LotNumber, Type, Quantity, BalanceAfter, Reference, UserName, At) =
        (e.DrugId, e.LotNumber, e.Type, e.Quantity, e.BalanceAfter, e.Reference, userName, DateTime.UtcNow);
}

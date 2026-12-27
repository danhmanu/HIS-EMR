using His.Web;
using Pha.Application;

/// <summary>Trả về kho thuốc đã giữ tạm mà EMR không xác nhận, ví dụ khi EMR sập giữa chừng.</summary>
internal sealed class ExpiredHoldCleaner(IServiceScopeFactory scopes, ILogger<ExpiredHoldCleaner> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(10));
        while (await timer.WaitForNextTickAsync(ct))
        {
            try
            {
                var count = await scopes.SendWithRetryAsync(new ReleaseExpiredHolds(), ct);
                if (count > 0) log.LogWarning("Đã trả về kho {Count} phiếu giữ tạm hết hạn", count);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                log.LogError(ex, "Lỗi khi trả phiếu giữ tạm hết hạn");
            }
        }
    }
}

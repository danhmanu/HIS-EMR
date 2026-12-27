using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Emr.Application;
using His.SharedKernel;
using Microsoft.Extensions.Logging;

namespace Emr.Infrastructure;

public sealed class PharmacyStockClient(HttpClient http, ILogger<PharmacyStockClient> log) : IPharmacyStock
{
    private sealed record Problem(string? Title);

    public async Task HoldAsync(StockHold hold, CancellationToken ct)
    {
        var reached = true;
        try
        {
            using var response = await http.PostAsJsonAsync("/internal/stock-holds", hold, ct);
            if (response.IsSuccessStatusCode) return;
            if (response.StatusCode is HttpStatusCode.UnprocessableEntity or HttpStatusCode.NotFound
                && (await response.Content.ReadFromJsonAsync<Problem>(ct))?.Title is { Length: > 0 } reason)
                throw new DomainException(reason);
            log.LogError("PHA trả {Status} khi giữ thuốc cho đơn {Code}", (int)response.StatusCode, hold.PrescriptionCode);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException || (ex is OperationCanceledException && !ct.IsCancellationRequested))
        {
            log.LogError("Không gọi được PHA khi giữ thuốc cho đơn {Code}: {Error}", hold.PrescriptionCode, ex.Message);
            reached = ex is not HttpRequestException { HttpRequestError: HttpRequestError.ConnectionError } && !IsConnectTimeout(ex);
        }
        // Hết thời gian chờ thì PHA có thể đã giữ thuốc; trả lại ngay để bác sĩ gửi lại không bị giữ hai lần.
        if (reached) await ReleaseAsync(hold.PrescriptionId);
        throw new ServiceUnavailableException("Chưa kiểm tra được kho dược nên đơn thuốc chưa được lưu. Hãy thử lại sau ít phút.");
    }

    /// <summary>Hết giờ khi còn đang kết nối (trước HttpClient.Timeout): yêu cầu chưa hề tới PHA.</summary>
    private static bool IsConnectTimeout(Exception ex) => ex is OperationCanceledException { InnerException: TimeoutException { InnerException: null } };

    public async Task ReleaseAsync(Guid prescriptionId)
    {
        try
        {
            using var response = await http.DeleteAsync($"/internal/stock-holds/{prescriptionId}");
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
        {
            log.LogWarning("Không trả được thuốc giữ tạm của đơn {Id}, PHA sẽ tự trả khi hết hạn: {Error}", prescriptionId, ex.Message);
        }
    }
}

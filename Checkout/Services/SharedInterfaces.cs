using QRCoder;

namespace Checkout.Services;

public interface IQrService { byte[] GeneratePng(string ticketCode); }
public interface IEmailService
{
    Task SendOrderConfirmationAsync(int orderId);
    Task SendEventCancelledAsync(IEnumerable<int> orderIds);
}
public interface IWaitingListService { Task NotifyAsync(int ticketTypeId, int returnedQuantity); }

// ===== BẢN GIẢ (M3 / M1 sẽ thay) =====
public class FakeQrService : IQrService
{
    public byte[] GeneratePng(string ticketCode)
    {
        using var gen = new QRCodeGenerator();
        var data = gen.CreateQrCode(ticketCode, QRCodeGenerator.ECCLevel.Q);
        return new PngByteQRCode(data).GetGraphic(10);
    }
}

public class FakeEmailService : IEmailService
{
    private readonly ILogger<FakeEmailService> _log;
    public FakeEmailService(ILogger<FakeEmailService> log) => _log = log;

    public Task SendOrderConfirmationAsync(int orderId)
    {
        _log.LogInformation("[FAKE EMAIL] Xác nhận đơn {OrderId}", orderId);
        return Task.CompletedTask;
    }
    public Task SendEventCancelledAsync(IEnumerable<int> orderIds)
    {
        _log.LogInformation("[FAKE EMAIL] Báo hủy sự kiện cho {Count} đơn", orderIds.Count());
        return Task.CompletedTask;
    }
}

public class FakeWaitingListService : IWaitingListService
{
    private readonly ILogger<FakeWaitingListService> _log;
    public FakeWaitingListService(ILogger<FakeWaitingListService> log) => _log = log;

    public Task NotifyAsync(int ticketTypeId, int returnedQuantity)
    {
        _log.LogInformation("[FAKE WAITING LIST] Trả {Qty} vé loại {Id}", returnedQuantity, ticketTypeId);
        return Task.CompletedTask;
    }
}
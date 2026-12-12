using Checkout.Data;
using Checkout.Models.Enums;
using Checkout.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Checkout.BackgroundServices;

public class ReminderService : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(10);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<ReminderService> _log;

    public ReminderService(IServiceScopeFactory scopeFactory, ILogger<ReminderService> log)
    {
        _scopeFactory = scopeFactory; _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(20), ct);   // chờ web khởi động xong
            using var timer = new PeriodicTimer(Interval);
            do
            {
                await RunOnceAsync(ct);
            }
            while (await timer.WaitForNextTickAsync(ct));
        }
        catch (OperationCanceledException)
        {
            // tắt ứng dụng, bỏ qua
        }
    }

    private async Task RunOnceAsync(CancellationToken ct)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var email = scope.ServiceProvider.GetRequiredService<IEmailService>();
            var opt = scope.ServiceProvider.GetRequiredService<IOptions<BookingOptions>>().Value;

            var now = DateTime.Now;
            var until = now.AddHours(opt.ReminderBeforeHours);

            // Đơn đã thanh toán, sự kiện còn mở bán và bắt đầu trong khoảng [bây giờ, bây giờ + N giờ], chưa nhắc
            var orderIds = await db.Orders.AsNoTracking()
                .Where(o => o.Status == OrderStatus.Paid
                            && o.ReminderSentAt == null
                            && o.Event.Status == EventStatus.Published
                            && o.Event.StartTime > now
                            && o.Event.StartTime <= until)
                .OrderBy(o => o.Id)
                .Take(50)
                .Select(o => o.Id)
                .ToListAsync(ct);

            foreach (var id in orderIds)
            {
                // "Giành" đơn trước (chỉ một lần chạy giành được), rồi mới gửi -> không bao giờ gửi trùng
                var claimed = await db.Orders
                    .Where(o => o.Id == id && o.ReminderSentAt == null)
                    .ExecuteUpdateAsync(s => s.SetProperty(o => o.ReminderSentAt, DateTime.Now), ct);
                if (claimed == 0) continue;

                var sent = await email.SendEventReminderAsync(id);
                if (!sent)
                {
                    // Gửi thất bại (hoặc chưa cấu hình email): trả lại để lần quét sau thử lại
                    await db.Orders.Where(o => o.Id == id)
                        .ExecuteUpdateAsync(s => s.SetProperty(o => o.ReminderSentAt, (DateTime?)null), ct);
                }
            }

            if (orderIds.Count > 0)
                _log.LogInformation("ReminderService xử lý {Count} đơn cần nhắc lịch", orderIds.Count);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            _log.LogError(ex, "ReminderService lỗi");
        }
    }
}

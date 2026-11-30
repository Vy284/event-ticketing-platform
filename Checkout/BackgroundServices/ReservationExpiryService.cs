using Checkout.Services;

namespace Checkout.BackgroundServices;

public class ReservationExpiryService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<ReservationExpiryService> _log;

    public ReservationExpiryService(IServiceScopeFactory scopeFactory, ILogger<ReservationExpiryService> log)
    {
        _scopeFactory = scopeFactory; _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
        while (await timer.WaitForNextTickAsync(ct))
        {
            try
            {
                // BackgroundService là singleton, DbContext là scoped -> phải tạo scope
                using var scope = _scopeFactory.CreateScope();
                var orders = scope.ServiceProvider.GetRequiredService<IOrderService>();
                var n = await orders.ExpireOverdueOrdersAsync();
                if (n > 0) _log.LogInformation("Đã nhả {Count} đơn hết hạn", n);
            }
            catch (Exception ex)
            {
                _log.LogError(ex, "ReservationExpiryService lỗi");
            }
        }
    }
}
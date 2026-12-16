using Checkout.Data;
using Checkout.Models.Common;
using Checkout.Models.Entities;
using Checkout.Models.Enums;
using Checkout.Models.ViewModels.Checkout;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Checkout.Services;

public record ReserveResult(bool Success, int? OrderId = null, bool IsExisting = false,
                            bool IsFree = false, string? Error = null);

public interface IOrderService
{
    Task<ReserveResult> ReserveAsync(int buyerId, int eventId, IDictionary<int, int> quantities);
    Task<OrderDetailViewModel?> GetOrderDetailAsync(int orderId, int buyerId);
    Task<PagedResult<OrderListItemViewModel>> GetMyOrdersAsync(int buyerId, int page);
    Task<(bool Ok, string? Error)> CancelOrderAsync(int orderId, int buyerId);
    Task<(bool Ok, string? Error)> CancelPendingOrderAsync(int orderId, int buyerId);
    Task<List<int>> CancelOrdersByEventAsync(int eventId);          // M1, M3 gọi
    Task<(bool Ok, string? Error)> ResendTicketsAsync(int orderId); // M3 gọi: tự kiểm tra quyền sở hữu TRƯỚC khi gọi
    Task<bool> OwnsOrderAsync(int orderId, int userId);
    Task<bool> OwnsTicketAsync(string ticketCode, int userId);
    Task<int?> GetPendingOrderIdAsync(int buyerId);
    Task<Dictionary<int, int>> GetPurchasedByTypeAsync(int buyerId, int eventId);
    Task<int> ExpireOverdueOrdersAsync();
}

public partial class OrderService : IOrderService
{
    private readonly ApplicationDbContext _db;
    private readonly IEmailService _email;
    private readonly IWaitingListService _waiting;
    private readonly BookingOptions _opt;
    private readonly ILogger<OrderService> _log;

    public OrderService(ApplicationDbContext db, IEmailService email, IWaitingListService waiting,
                        IOptions<BookingOptions> opt, ILogger<OrderService> log)
    {
        _db = db; _email = email; _waiting = waiting; _opt = opt.Value; _log = log;
    }

    // ============ ĐIỀU KIỆN BÁN (mục 1.3) – một chỗ duy nhất ============
    // TODO(M1): thêm "sự kiện Suspended" và "OrganizerProfiles.Status == Approved" vào đây
    //           (và vào ConfirmPaymentAsync trong OrderService.Payment.cs).
    private static string? CheckSellable(Event ev, DateTime now)
    {
        if (ev.Status != EventStatus.Published || ev.EndTime <= now)
            return "Sự kiện không còn mở bán.";
        return null;
    }

    // ============ GIỮ CHỖ (mục 1.4 bước 1) ============
    public async Task<ReserveResult> ReserveAsync(int buyerId, int eventId, IDictionary<int, int> quantities)
    {
        var wanted = quantities.Where(x => x.Value > 0).OrderBy(x => x.Key).ToList();   // theo TicketTypeId
        if (wanted.Count == 0) return new(false, Error: "Bạn chưa chọn vé nào.");

        var max = _opt.MaxTicketsPerBuyer;
        if (wanted.Any(x => x.Value > max))
            return new(false, Error: $"Tối đa {max} vé cho mỗi loại vé.");

        await ExpireOverdueForBuyerAsync(buyerId);   // đơn quá hạn thì hết hạn ngay rồi mới đặt mới

        ReserveResult result;
        try
        {
            result = await ReserveCoreAsync(buyerId, eventId, wanted);
        }
        catch (DbUpdateException)
        {
            // Hai request cùng lúc: chỉ mục unique Orders(BuyerId) WHERE PendingPayment chặn đơn thứ hai
            _db.ChangeTracker.Clear();
            var pid = await GetPendingOrderIdAsync(buyerId);
            if (pid != null) return new(true, pid, IsExisting: true);
            throw;
        }

        if (result is { Success: true, IsFree: true })
            await SafeSendConfirmationAsync(result.OrderId!.Value);   // email SAU commit
        return result;
    }

    private async Task<ReserveResult> ReserveCoreAsync(int buyerId, int eventId, List<KeyValuePair<int, int>> wanted)
    {
        // Return mà chưa CommitAsync => dispose transaction = rollback
        await using var tx = await _db.Database.BeginTransactionAsync();

        // 1) Khóa dòng sự kiện
        await _db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT Id FROM Events WITH (UPDLOCK, ROWLOCK) WHERE Id = {eventId}");

        // 2) Kiểm tra điều kiện bán (đọc lại SAU khi có khóa)
        var now = AppClock.Now;
        var ev = await _db.Events.AsNoTracking().Include(e => e.TicketTypes)
            .FirstOrDefaultAsync(e => e.Id == eventId);
        if (ev == null) return new(false, Error: "Sự kiện không tồn tại.");
        var sellError = CheckSellable(ev, now);
        if (sellError != null) return new(false, Error: sellError);

        decimal total = 0;
        var items = new List<OrderItem>();
        foreach (var (typeId, qty) in wanted)
        {
            var t = ev.TicketTypes.FirstOrDefault(x => x.Id == typeId);
            if (t == null) return new(false, Error: "Loại vé không hợp lệ.");
            if (now < t.SaleStartTime || now > t.SaleEndTime)
                return new(false, Error: $"Loại vé \"{t.Name}\" chưa hoặc không còn mở bán.");
            total += t.Price * qty;
            items.Add(new OrderItem { TicketTypeId = t.Id, Quantity = qty, UnitPrice = t.Price });
        }

        // 3) Mỗi người một đơn chờ. Đơn miễn phí KHÔNG bị chặn bởi đơn chờ (kể cả sự kiện khác)
        var isFree = total == 0;
        if (!isFree)
        {
            var pid = await GetPendingOrderIdAsync(buyerId);
            if (pid != null) return new(true, pid, IsExisting: true);
        }

        // 4) Giới hạn mua theo NGƯỜI MUA: cộng cả Paid và PendingPayment
        var max = _opt.MaxTicketsPerBuyer;
        var bought = await GetPurchasedByTypeAsync(buyerId, eventId);
        foreach (var it in items)
        {
            var already = bought.GetValueOrDefault(it.TicketTypeId);
            if (already + it.Quantity > max)
            {
                var name = ev.TicketTypes.First(x => x.Id == it.TicketTypeId).Name;
                return new(false, Error: already == 0
                    ? $"Tối đa {max} vé cho mỗi loại vé."
                    : $"Loại vé \"{name}\": bạn đã mua/giữ {already} vé, chỉ được thêm {Math.Max(0, max - already)} vé (tối đa {max}).");
            }
        }

        // 5) Trừ kho theo thứ tự TicketTypeId (đã sắp) để tránh deadlock
        foreach (var it in items)
        {
            var id = it.TicketTypeId;
            var qty = it.Quantity;
            var affected = await _db.TicketTypes
                .Where(t => t.Id == id && t.AvailableQuantity >= qty)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.AvailableQuantity, t => t.AvailableQuantity - qty));
            if (affected == 0) return new(false, Error: "Rất tiếc, vé đã hết hoặc không đủ số lượng.");
        }

        // 6) Tạo đơn (miễn phí: Paid + sinh vé luôn, cùng transaction)
        var order = new Order
        {
            EventId = eventId,
            BuyerId = buyerId,
            OrderCode = "ORD-" + Guid.NewGuid().ToString("N")[..10].ToUpper(),
            TotalAmount = total,
            Status = isFree ? OrderStatus.Paid : OrderStatus.PendingPayment,
            PaymentMethod = isFree ? "Free" : null,
            PaidAt = isFree ? now : null,
            ExpiresAt = isFree ? now : now.AddMinutes(_opt.ReservationMinutes),
            CreatedAt = now,
            Items = items
        };
        if (isFree)
            foreach (var it in items)
                for (var n = 0; n < it.Quantity; n++)
                    order.Tickets.Add(NewTicket(it.TicketTypeId));

        _db.Orders.Add(order);
        await _db.SaveChangesAsync();
        await tx.CommitAsync();
        return new(true, order.Id, IsFree: isFree);
    }

    public Task<int?> GetPendingOrderIdAsync(int buyerId) =>
        _db.Orders.AsNoTracking()
            .Where(o => o.BuyerId == buyerId && o.Status == OrderStatus.PendingPayment)
            .Select(o => (int?)o.Id).FirstOrDefaultAsync();

    // Số vé người này đã mua/đang giữ theo từng loại vé của sự kiện
    public Task<Dictionary<int, int>> GetPurchasedByTypeAsync(int buyerId, int eventId) =>
        _db.OrderItems.AsNoTracking()
            .Where(i => i.Order.BuyerId == buyerId && i.Order.EventId == eventId
                        && (i.Order.Status == OrderStatus.Paid || i.Order.Status == OrderStatus.PendingPayment))
            .GroupBy(i => i.TicketTypeId)
            .Select(g => new { Id = g.Key, Qty = g.Sum(x => x.Quantity) })
            .ToDictionaryAsync(x => x.Id, x => x.Qty);

    // ============ NHẢ VÉ ĐƠN HẾT HẠN (mục 1.4 bước 3) ============
    public async Task<int> ExpireOverdueOrdersAsync()
    {
        var now = AppClock.Now;
        var ids = await _db.Orders.AsNoTracking()
            .Where(o => o.Status == OrderStatus.PendingPayment && o.ExpiresAt <= now)
            .Select(o => o.Id).ToListAsync();

        var n = 0;
        foreach (var id in ids)
            if (await ReleaseOrderAsync(id, OrderStatus.Expired)) n++;
        return n;
    }

    private async Task ExpireOverdueForBuyerAsync(int buyerId)
    {
        var now = AppClock.Now;
        var ids = await _db.Orders.AsNoTracking()
            .Where(o => o.BuyerId == buyerId && o.Status == OrderStatus.PendingPayment && o.ExpiresAt <= now)
            .Select(o => o.Id).ToListAsync();
        foreach (var id in ids) await ReleaseOrderAsync(id, OrderStatus.Expired);
    }

    // ============ XEM ĐƠN / VÉ ============
    public async Task<OrderDetailViewModel?> GetOrderDetailAsync(int orderId, int buyerId)
    {
        await ExpireOverdueForBuyerAsync(buyerId);

        var vm = await _db.Orders.AsNoTracking()
            .Where(o => o.Id == orderId && o.BuyerId == buyerId)
            .Select(o => new OrderDetailViewModel
            {
                Id = o.Id,
                OrderCode = o.OrderCode,
                EventId = o.EventId,
                EventTitle = o.Event.Title,
                EventStart = o.Event.StartTime,
                EventScheduleChangedAt = o.Event.ScheduleChangedAt,
                Location = o.Event.Location,
                Status = o.Status,
                TotalAmount = o.TotalAmount,
                CreatedAt = o.CreatedAt,
                PaidAt = o.PaidAt,
                ExpiresAt = o.ExpiresAt,
                HasRefundPending = _db.PaymentTransactions.Any(p => p.OrderId == o.Id
                    && p.Type == PaymentType.Payment
                    && (p.Status == PaymentStatus.NeedsRefund || p.Status == PaymentStatus.Refunded)),
                Items = o.Items.Select(i => new OrderLineViewModel
                {
                    TicketTypeName = i.TicketType.Name,
                    Quantity = i.Quantity,
                    UnitPrice = i.UnitPrice
                }).ToList(),
                Tickets = o.Tickets.OrderBy(t => t.Id).Select(t => new TicketLineViewModel
                {
                    Id = t.Id,
                    TicketCode = t.TicketCode,
                    TicketTypeName = t.TicketType.Name,
                    Status = t.Status
                }).ToList()
            })
            .FirstOrDefaultAsync();

        if (vm != null)
        {
            var now = AppClock.Now;
            vm.CancelDeadline = CancelDeadline(vm.EventStart, vm.CreatedAt, vm.EventScheduleChangedAt);
            vm.CanCancel = vm.Status == OrderStatus.Paid
                           && now < vm.EventStart && now <= vm.CancelDeadline
                           && vm.Tickets.All(t => t.Status == TicketStatus.Active);
        }
        return vm;
    }

    public async Task<PagedResult<OrderListItemViewModel>> GetMyOrdersAsync(int buyerId, int page)
    {
        await ExpireOverdueForBuyerAsync(buyerId);

        return await _db.Orders.AsNoTracking()
            .Where(o => o.BuyerId == buyerId)
            .OrderByDescending(o => o.CreatedAt).ThenByDescending(o => o.Id)
            .Select(o => new OrderListItemViewModel
            {
                Id = o.Id,
                OrderCode = o.OrderCode,
                EventTitle = o.Event.Title,
                EventStart = o.Event.StartTime,
                Status = o.Status,
                TotalAmount = o.TotalAmount,
                TicketCount = o.Items.Sum(i => i.Quantity),
                CreatedAt = o.CreatedAt
            })
            .ToPagedResultAsync(page, 10);
    }

    public Task<bool> OwnsOrderAsync(int orderId, int userId) =>
        _db.Orders.AnyAsync(o => o.Id == orderId && o.BuyerId == userId);

    public Task<bool> OwnsTicketAsync(string ticketCode, int userId) =>
        _db.Tickets.AnyAsync(t => t.TicketCode == ticketCode && t.Order.BuyerId == userId);

    // Đơn tạo TRƯỚC ScheduleChangedAt: hủy được đến trước giờ bắt đầu; còn lại phải trước N giờ
    private DateTime CancelDeadline(DateTime start, DateTime orderCreatedAt, DateTime? scheduleChangedAt) =>
        scheduleChangedAt != null && orderCreatedAt < scheduleChangedAt
            ? start
            : start.AddHours(-_opt.CancelBeforeHours);

    // ============ HỦY ĐƠN ============
    public async Task<(bool Ok, string? Error)> CancelPendingOrderAsync(int orderId, int buyerId)
    {
        var st = await _db.Orders.AsNoTracking()
            .Where(o => o.Id == orderId && o.BuyerId == buyerId)
            .Select(o => (OrderStatus?)o.Status).FirstOrDefaultAsync();
        if (st == null) return (false, "Không tìm thấy đơn.");
        if (st != OrderStatus.PendingPayment) return (false, "Đơn này không còn ở trạng thái chờ thanh toán.");

        return await ReleaseOrderAsync(orderId, OrderStatus.Cancelled)
            ? (true, null)
            : (false, "Đơn đã được xử lý trước đó.");
    }

    public async Task<(bool Ok, string? Error)> CancelOrderAsync(int orderId, int buyerId)
    {
        var o = await _db.Orders.AsNoTracking()
            .Where(x => x.Id == orderId && x.BuyerId == buyerId)
            .Select(x => new
            {
                x.Status,
                x.OrderCode,
                x.TotalAmount,
                x.CreatedAt,
                Start = x.Event.StartTime,
                Changed = x.Event.ScheduleChangedAt
            }).FirstOrDefaultAsync();
        if (o == null) return (false, "Không tìm thấy đơn.");

        if (o.Status == OrderStatus.PendingPayment) return await CancelPendingOrderAsync(orderId, buyerId);
        if (o.Status != OrderStatus.Paid) return (false, "Đơn này không thể hủy.");

        var now = AppClock.Now;
        if (now >= o.Start) return (false, "Sự kiện đã bắt đầu nên không thể hủy.");
        if (now > CancelDeadline(o.Start, o.CreatedAt, o.Changed))
            return (false, $"Chỉ được hủy trước giờ bắt đầu ít nhất {_opt.CancelBeforeHours} giờ.");
        if (await _db.Tickets.AnyAsync(t => t.OrderId == orderId && t.Status == TicketStatus.Used))
            return (false, "Đơn có vé đã được sử dụng nên không thể hủy.");

        List<(int TicketTypeId, int Quantity)> returned;
        await using (var tx = await _db.Database.BeginTransactionAsync())
        {
            // Đổi vé Active -> Cancelled TRƯỚC; số dòng phải bằng số vé của đơn
            var expected = await _db.Tickets.CountAsync(t => t.OrderId == orderId);
            var cancelledTickets = await _db.Tickets
                .Where(t => t.OrderId == orderId && t.Status == TicketStatus.Active)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.Status, TicketStatus.Cancelled));
            if (cancelledTickets != expected)
                return (false, "Có vé vừa được sử dụng nên không thể hủy đơn.");   // dispose = rollback

            var affected = await _db.Orders
                .Where(x => x.Id == orderId && x.Status == OrderStatus.Paid)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(x => x.Status, OrderStatus.Cancelled)
                    .SetProperty(x => x.CancelledAt, now));
            if (affected == 0) return (false, "Đơn đã được xử lý trước đó.");

            returned = await RestockCoreAsync(orderId);

            if (o.TotalAmount > 0)
            {
                var provider = await _db.PaymentTransactions.AsNoTracking()
                    .Where(p => p.OrderId == orderId && p.Type == PaymentType.Payment && p.Status == PaymentStatus.Success)
                    .Select(p => p.Provider).FirstOrDefaultAsync() ?? "Fake";
                _db.PaymentTransactions.Add(NewRefund(orderId, o.OrderCode, provider, o.TotalAmount, now));
                await _db.SaveChangesAsync();
            }
            await tx.CommitAsync();
        }

        foreach (var (typeId, qty) in returned) await _waiting.NotifyAsync(typeId, qty);
        return (true, null);
    }

    // ============ HỦY HÀNG LOẠT KHI SỰ KIỆN BỊ HỦY (mục 1.6) ============
    // Gọi SAU khi sự kiện đã commit trạng thái Cancelled. Không trả kho, không gọi waiting list.
    // Trả về id các đơn bị hủy để người gọi gửi email (nền).
    public async Task<List<int>> CancelOrdersByEventAsync(int eventId)
    {
        var now = AppClock.Now;
        await using var tx = await _db.Database.BeginTransactionAsync();

        var orders = await _db.Orders.AsNoTracking()
            .Where(o => o.EventId == eventId
                        && (o.Status == OrderStatus.PendingPayment || o.Status == OrderStatus.Paid))
            .Select(o => new { o.Id, o.OrderCode, o.Status, o.TotalAmount }).ToListAsync();
        if (orders.Count == 0) return new();

        var ids = orders.Select(o => o.Id).ToList();
        var refundable = orders.Where(o => o.Status == OrderStatus.Paid && o.TotalAmount > 0).ToList();
        var refundIds = refundable.Select(o => o.Id).ToList();
        var providers = await _db.PaymentTransactions.AsNoTracking()
            .Where(p => refundIds.Contains(p.OrderId) && p.Type == PaymentType.Payment && p.Status == PaymentStatus.Success)
            .Select(p => new { p.OrderId, p.Provider }).ToListAsync();

        await _db.Orders
            .Where(o => ids.Contains(o.Id)
                        && (o.Status == OrderStatus.PendingPayment || o.Status == OrderStatus.Paid))
            .ExecuteUpdateAsync(s => s
                .SetProperty(o => o.Status, OrderStatus.Cancelled)
                .SetProperty(o => o.CancelledAt, now));
        await _db.Tickets.Where(t => ids.Contains(t.OrderId) && t.Status == TicketStatus.Active)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.Status, TicketStatus.Cancelled));

        foreach (var o in refundable)   // hoàn tiền chỉ mô phỏng
        {
            var provider = providers.FirstOrDefault(p => p.OrderId == o.Id)?.Provider ?? "Fake";
            _db.PaymentTransactions.Add(NewRefund(o.Id, o.OrderCode, provider, o.TotalAmount, now));
        }
        await _db.SaveChangesAsync();
        await tx.CommitAsync();
        return ids;
    }

    // ============ GỬI LẠI EMAIL VÉ ============
    public async Task<(bool Ok, string? Error)> ResendTicketsAsync(int orderId)
    {
        var paid = await _db.Orders.AsNoTracking()
            .AnyAsync(o => o.Id == orderId && o.Status == OrderStatus.Paid);
        if (!paid) return (false, "Chỉ gửi lại vé cho đơn đã thanh toán.");

        try
        {
            await _email.SendOrderConfirmationAsync(orderId);
            return (true, null);
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Gửi lại vé đơn {OrderId} lỗi", orderId);
            return (false, "Không gửi được email lúc này, vui lòng thử lại sau.");
        }
    }

    // ============ HÀM PHỤ ============
    // Hết hạn / hủy / thất bại: đổi trạng thái có điều kiện TRƯỚC; được 1 dòng mới cộng kho
    // Chạy trong transaction của người gọi. null = không đổi được (đã có người xử lý).
    private async Task<List<(int TicketTypeId, int Quantity)>?> ReleaseCoreAsync(int orderId, OrderStatus newStatus)
    {
        DateTime? cancelledAt = newStatus == OrderStatus.Cancelled ? AppClock.Now : null;
        var affected = await _db.Orders
            .Where(o => o.Id == orderId && o.Status == OrderStatus.PendingPayment)
            .ExecuteUpdateAsync(s => s
                .SetProperty(o => o.Status, newStatus)
                .SetProperty(o => o.CancelledAt, cancelledAt));
        return affected == 0 ? null : await RestockCoreAsync(orderId);
    }

    private async Task<bool> ReleaseOrderAsync(int orderId, OrderStatus newStatus)
    {
        List<(int TicketTypeId, int Quantity)> returned;
        await using (var tx = await _db.Database.BeginTransactionAsync())
        {
            var r = await ReleaseCoreAsync(orderId, newStatus);
            if (r == null) return false;       // dispose = rollback
            returned = r;
            await tx.CommitAsync();
        }
        foreach (var (typeId, qty) in returned) await _waiting.NotifyAsync(typeId, qty);   // sau commit
        return true;
    }

    private async Task<List<(int TicketTypeId, int Quantity)>> RestockCoreAsync(int orderId)
    {
        var items = await _db.OrderItems.AsNoTracking().Where(i => i.OrderId == orderId)
            .OrderBy(i => i.TicketTypeId)
            .Select(i => new { i.TicketTypeId, i.Quantity }).ToListAsync();

        foreach (var it in items)
        {
            var id = it.TicketTypeId;
            var q = it.Quantity;
            await _db.TicketTypes.Where(t => t.Id == id)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.AvailableQuantity, t => t.AvailableQuantity + q));
        }
        return items.Select(i => (i.TicketTypeId, i.Quantity)).ToList();
    }

    private static PaymentTransaction NewRefund(int orderId, string orderCode, string provider, decimal amount, DateTime now) => new()
    {
        OrderId = orderId,
        Provider = provider,
        TxnRef = "RF-" + orderCode,
        Type = PaymentType.Refund,
        Amount = amount,
        Status = PaymentStatus.Success,
        RawResponse = "Hoàn tiền mô phỏng (không chuyển tiền thật)",
        CreatedAt = now
    };

    private static Ticket NewTicket(int ticketTypeId) => new()
    {
        TicketTypeId = ticketTypeId,
        TicketCode = Guid.NewGuid().ToString(),
        Status = TicketStatus.Active
    };

    private async Task SafeSendConfirmationAsync(int orderId)
    {
        try { await _email.SendOrderConfirmationAsync(orderId); }
        catch (Exception ex) { _log.LogError(ex, "Gửi mail xác nhận đơn {OrderId} lỗi", orderId); }
    }
}
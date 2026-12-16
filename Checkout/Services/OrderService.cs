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

public enum PayOutcome { Paid, Failed, Expired, NotFound }

public interface IOrderService
{
    Task<ReserveResult> ReserveAsync(int buyerId, int eventId, IDictionary<int, int> quantities);
    Task<PayOutcome> PayAsync(int orderId, int buyerId, bool success);
    Task<OrderDetailViewModel?> GetOrderDetailAsync(int orderId, int buyerId);
    Task<PagedResult<OrderListItemViewModel>> GetMyOrdersAsync(int buyerId, int page);
    Task<(bool Ok, string? Error)> CancelOrderAsync(int orderId, int buyerId);
    Task<List<int>> CancelOrdersByEventAsync(int eventId);   // M3 gọi khi hủy sự kiện
    Task<bool> OwnsTicketAsync(string ticketCode, int userId);
    Task<int> ExpireOverdueOrdersAsync();
}

public class OrderService : IOrderService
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

    // ============ GIỮ CHỖ ============
    public async Task<ReserveResult> ReserveAsync(int buyerId, int eventId, IDictionary<int, int> quantities)
    {
        await ExpireOverdueOrdersAsync();

        var wanted = quantities.Where(x => x.Value > 0)
                               .OrderBy(x => x.Key)          // theo TicketTypeId → tránh deadlock
                               .ToList();
        if (wanted.Count == 0)
            return new(false, Error: "Bạn chưa chọn vé nào.");

        if (wanted.Any(x => x.Value > _opt.MaxTicketsPerType))
            return new(false, Error: $"Tối đa {_opt.MaxTicketsPerType} vé cho mỗi loại vé.");

        // Mỗi người chỉ 1 đơn PendingPayment
        var existingId = await GetPendingOrderIdAsync(buyerId);
        if (existingId != null)
            return new(true, existingId, IsExisting: true);

        var now = DateTime.UtcNow; // teamspec: lưu/so sánh UTC

        // ===== 1 transaction =====
        await using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            // Khóa sự kiện (UPDLOCK) – teamspec 1.4
            var ev = await _db.Events
                .FromSqlRaw(
                    "SELECT * FROM Events WITH (UPDLOCK) WHERE Id = {0}", eventId)
                .Include(e => e.TicketTypes)
                .FirstOrDefaultAsync();

            if (ev == null
                || ev.Status != EventStatus.Published
                || ev.EndTime <= now)
            {
                await tx.RollbackAsync();
                return new(false, Error: "Sự kiện không còn mở bán.");
            }
            // TODO (khi M1 có OrganizerProfiles):
            // kiểm tra Organizer Profile Status == Approved

            decimal total = 0;
            var items = new List<OrderItem>();

            foreach (var (typeId, qty) in wanted)
            {
                var t = ev.TicketTypes.FirstOrDefault(x => x.Id == typeId);
                if (t == null)
                {
                    await tx.RollbackAsync();
                    return new(false, Error: "Loại vé không hợp lệ.");
                }
                if (now < t.SaleStartTime || now > t.SaleEndTime)
                {
                    await tx.RollbackAsync();
                    return new(false, Error: $"Loại vé \"{t.Name}\" chưa hoặc không còn mở bán.");
                }

                // Giới hạn tối đa vé / loại / người mua (Paid + PendingPayment)
                var alreadyBought = await _db.OrderItems
                    .Where(oi => oi.TicketTypeId == typeId
                              && oi.Order.BuyerId == buyerId
                              && (oi.Order.Status == OrderStatus.Paid
                               || oi.Order.Status == OrderStatus.PendingPayment))
                    .SumAsync(oi => (int?)oi.Quantity) ?? 0;

                if (alreadyBought + qty > _opt.MaxTicketsPerType)
                {
                    await tx.RollbackAsync();
                    return new(false, Error:
                        $"Bạn đã có {alreadyBought} vé \"{t.Name}\". Tối đa {_opt.MaxTicketsPerType} vé/loại.");
                }

                total += t.Price * qty;
                items.Add(new OrderItem
                {
                    TicketTypeId = t.Id,
                    Quantity = qty,
                    UnitPrice = t.Price
                });
            }

            var isFree = total == 0;

            var order = new Order
            {
                EventId = eventId,
                BuyerId = buyerId,
                OrderCode = "ORD-" + Guid.NewGuid().ToString("N")[..10].ToUpper(),
                TotalAmount = total,
                Status = isFree ? OrderStatus.Paid : OrderStatus.PendingPayment,
                PaymentMethod = isFree ? "Free" : null,
                PaidAt = isFree ? now : null,
                ExpiresAt = now.AddMinutes(_opt.ReservationMinutes),
                CreatedAt = now,
                Items = items
            };

            if (isFree)
            {
                foreach (var it in items)
                    for (var n = 0; n < it.Quantity; n++)
                        order.Tickets.Add(NewTicket(it.TicketTypeId));
            }

            // Trừ kho có điều kiện – không bán lố
            foreach (var it in items)
            {
                var affected = await _db.TicketTypes
                    .Where(t => t.Id == it.TicketTypeId && t.AvailableQuantity >= it.Quantity)
                    .ExecuteUpdateAsync(s => s.SetProperty(
                        t => t.AvailableQuantity,
                        t => t.AvailableQuantity - it.Quantity));

                if (affected == 0)
                {
                    await tx.RollbackAsync();
                    return new(false, Error: "Rất tiếc, vé đã hết hoặc không đủ số lượng.");
                }
            }

            _db.Orders.Add(order);
            await _db.SaveChangesAsync();
            await tx.CommitAsync();

            if (isFree)
                await SafeSendConfirmationAsync(order.Id);

            return new(true, order.Id, IsFree: isFree);
        }
        catch (DbUpdateException)
        {
            await tx.RollbackAsync();
            _db.ChangeTracker.Clear();

            // Race: đã có đơn PendingPayment → trả về đơn đó
            var pid = await GetPendingOrderIdAsync(buyerId);
            if (pid != null) return new(true, pid, IsExisting: true);
            throw;
        }
    }

    // ============ THANH TOÁN SANDBOX ============
    public async Task<PayOutcome> PayAsync(int orderId, int buyerId, bool success)
    {
        var orderInfo = await _db.Orders.AsNoTracking()
            .Where(o => o.Id == orderId && o.BuyerId == buyerId)
            .Select(o => new { o.Status, o.EventId, o.ExpiresAt })
            .FirstOrDefaultAsync();

        if (orderInfo == null) return PayOutcome.NotFound;
        if (orderInfo.Status == OrderStatus.Paid) return PayOutcome.Paid;

        if (!success)
        {
            await ReleaseOrderAsync(orderId, OrderStatus.Cancelled);
            return PayOutcome.Failed;
        }

        var now = DateTime.UtcNow;

        await using var tx = await _db.Database.BeginTransactionAsync();

        // Kiểm tra lại sự kiện còn Published (teamspec 1.4 bước 2)
        var evOk = await _db.Events.AsNoTracking()
            .AnyAsync(e => e.Id == orderInfo.EventId
                        && e.Status == EventStatus.Published
                        && e.EndTime > now);
        // TODO: && OrganizerProfile.Status == Approved

        if (!evOk)
        {
            // Không sinh vé → trả kho + NeedsRefund (sau này)
            await tx.RollbackAsync();
            await ReleaseOrderAsync(orderId, OrderStatus.Cancelled);
            return PayOutcome.Failed;
        }

        var affected = await _db.Orders
            .Where(o => o.Id == orderId
                     && o.Status == OrderStatus.PendingPayment
                     && o.ExpiresAt > now)
            .ExecuteUpdateAsync(s => s
                .SetProperty(o => o.Status, OrderStatus.Paid)
                .SetProperty(o => o.PaidAt, now)
                .SetProperty(o => o.PaymentMethod, "Sandbox"));

        if (affected == 0)
        {
            await tx.RollbackAsync();
            await ReleaseOrderAsync(orderId, OrderStatus.Expired);
            var st = await _db.Orders.AsNoTracking()
                .Where(o => o.Id == orderId)
                .Select(o => o.Status)
                .FirstAsync();
            return st == OrderStatus.Paid ? PayOutcome.Paid : PayOutcome.Expired;
        }

        // Sinh Ticket
        var items = await _db.OrderItems.AsNoTracking()
            .Where(i => i.OrderId == orderId)
            .ToListAsync();

        foreach (var it in items)
            for (var n = 0; n < it.Quantity; n++)
            {
                var t = NewTicket(it.TicketTypeId);
                t.OrderId = orderId;
                _db.Tickets.Add(t);
            }

        await _db.SaveChangesAsync();
        await tx.CommitAsync();

        await SafeSendConfirmationAsync(orderId);
        return PayOutcome.Paid;
    }

    // ============ NHẢ VÉ ĐƠN HẾT HẠN ============
    public async Task<int> ExpireOverdueOrdersAsync()
    {
        var now = DateTime.UtcNow;
        var ids = await _db.Orders.AsNoTracking()
            .Where(o => o.Status == OrderStatus.PendingPayment && o.ExpiresAt <= now)
            .Select(o => o.Id).ToListAsync();

        var n = 0;
        foreach (var id in ids)
            if (await ReleaseOrderAsync(id, OrderStatus.Expired)) n++;
        return n;
    }

    // ============ XEM ĐƠN / VÉ ============
    public async Task<OrderDetailViewModel?> GetOrderDetailAsync(int orderId, int buyerId)
    {
        await ExpireOverdueOrdersAsync();

        var vm = await _db.Orders.AsNoTracking()
            .Where(o => o.Id == orderId && o.BuyerId == buyerId)
            .Select(o => new OrderDetailViewModel
            {
                Id = o.Id,
                OrderCode = o.OrderCode,
                EventId = o.EventId,
                EventTitle = o.Event.Title,
                EventStart = o.Event.StartTime,
                Location = o.Event.Location,
                Status = o.Status,
                TotalAmount = o.TotalAmount,
                CreatedAt = o.CreatedAt,
                PaidAt = o.PaidAt,
                ExpiresAt = o.ExpiresAt,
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
            vm.CancelDeadline = vm.EventStart.AddHours(-_opt.CancelBeforeHours);
            vm.CanCancel = vm.Status == OrderStatus.Paid
                           && DateTime.UtcNow <= vm.CancelDeadline
                           && vm.Tickets.All(t => t.Status == TicketStatus.Active);
        }
        return vm;
    }

    public async Task<PagedResult<OrderListItemViewModel>> GetMyOrdersAsync(int buyerId, int page)
    {
        await ExpireOverdueOrdersAsync();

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

    public Task<bool> OwnsTicketAsync(string ticketCode, int userId) =>
        _db.Tickets.AnyAsync(t => t.TicketCode == ticketCode && t.Order.BuyerId == userId);

    // ============ HỦY ĐƠN (theo chính sách) ============
    public async Task<(bool Ok, string? Error)> CancelOrderAsync(int orderId, int buyerId)
    {
        var o = await _db.Orders.AsNoTracking()
            .Where(x => x.Id == orderId && x.BuyerId == buyerId)
            .Select(x => new { x.Status, Start = x.Event.StartTime }).FirstOrDefaultAsync();
        if (o == null) return (false, "Không tìm thấy đơn.");

        if (o.Status == OrderStatus.PendingPayment)
        {
            await ReleaseOrderAsync(orderId, OrderStatus.Cancelled);
            return (true, null);
        }
        if (o.Status != OrderStatus.Paid) return (false, "Đơn này không thể hủy.");

        var now = DateTime.UtcNow;
        if (o.Start - now < TimeSpan.FromHours(_opt.CancelBeforeHours))
            return (false, $"Chỉ được hủy trước giờ bắt đầu ít nhất {_opt.CancelBeforeHours} giờ.");
        if (await _db.Tickets.AnyAsync(t => t.OrderId == orderId && t.Status == TicketStatus.Used))
            return (false, "Đơn có vé đã được sử dụng nên không thể hủy.");

        await using var tx = await _db.Database.BeginTransactionAsync();
        var affected = await _db.Orders
            .Where(x => x.Id == orderId && x.Status == OrderStatus.Paid)
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.Status, OrderStatus.Cancelled)
                .SetProperty(x => x.CancelledAt, now));
        if (affected == 0)
        {
            await tx.RollbackAsync();
            return (false, "Đơn đã được xử lý trước đó.");
        }

        await _db.Tickets.Where(t => t.OrderId == orderId && t.Status == TicketStatus.Active)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.Status, TicketStatus.Cancelled));

        var returned = await RestockAsync(orderId);
        await tx.CommitAsync();

        foreach (var (typeId, qty) in returned) await _waiting.NotifyAsync(typeId, qty);
        return (true, null);
    }

    // ============ HỦY HÀNG LOẠT KHI SỰ KIỆN BỊ HỦY (M3 gọi) ============
    public async Task<List<int>> CancelOrdersByEventAsync(int eventId)
    {
        var now = DateTime.UtcNow;
        var ids = await _db.Orders.AsNoTracking()
            .Where(o => o.EventId == eventId &&
                        (o.Status == OrderStatus.PendingPayment || o.Status == OrderStatus.Paid))
            .Select(o => o.Id).ToListAsync();
        if (ids.Count == 0) return ids;

        await using var tx = await _db.Database.BeginTransactionAsync();
        await _db.Orders.Where(o => ids.Contains(o.Id))
            .ExecuteUpdateAsync(s => s
                .SetProperty(o => o.Status, OrderStatus.Cancelled)
                .SetProperty(o => o.CancelledAt, now));
        await _db.Tickets.Where(t => ids.Contains(t.OrderId) && t.Status == TicketStatus.Active)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.Status, TicketStatus.Cancelled));
        await tx.CommitAsync();

        // Không trả kho, không gọi waiting list (sự kiện đã hủy). Hoàn tiền chỉ mô phỏng.
        return ids;
    }

    // ============ HÀM PHỤ ============
    private async Task<bool> ReleaseOrderAsync(int orderId, OrderStatus newStatus)
    {
        await using var tx = await _db.Database.BeginTransactionAsync();

        var affected = await _db.Orders
            .Where(o => o.Id == orderId && o.Status == OrderStatus.PendingPayment)
            .ExecuteUpdateAsync(s => s.SetProperty(o => o.Status, newStatus));
        if (affected == 0)
        {
            await tx.RollbackAsync();
            return false;
        }

        var returned = await RestockAsync(orderId);
        await tx.CommitAsync();

        foreach (var (typeId, qty) in returned) await _waiting.NotifyAsync(typeId, qty);
        return true;
    }

    private async Task<List<(int TicketTypeId, int Quantity)>> RestockAsync(int orderId)
    {
        var items = await _db.OrderItems.AsNoTracking().Where(i => i.OrderId == orderId)
            .Select(i => new { i.TicketTypeId, i.Quantity }).ToListAsync();

        foreach (var it in items)
        {
            var id = it.TicketTypeId;
            var q = it.Quantity;
            await _db.TicketTypes.Where(t => t.Id == id)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.AvailableQuantity,
                                                       t => t.AvailableQuantity + q));
        }
        return items.Select(i => (i.TicketTypeId, i.Quantity)).ToList();
    }

    private Task<int?> GetPendingOrderIdAsync(int buyerId) =>
        _db.Orders.Where(o => o.BuyerId == buyerId && o.Status == OrderStatus.PendingPayment)
            .Select(o => (int?)o.Id).FirstOrDefaultAsync();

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
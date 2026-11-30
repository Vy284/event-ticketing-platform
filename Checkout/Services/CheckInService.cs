using Checkout.Data;
using Checkout.Models.Enums;
using Microsoft.EntityFrameworkCore;

namespace Checkout.Services;

public record CheckInResult(bool Ok, string Message, string? EventTitle = null, string? TicketType = null, string? Buyer = null);

public interface ICheckInService
{
    Task<CheckInResult> CheckInAsync(int staffId, string? ticketCode);
}

public class CheckInService : ICheckInService
{
    private readonly ApplicationDbContext _db;
    public CheckInService(ApplicationDbContext db) => _db = db;

    public async Task<CheckInResult> CheckInAsync(int staffId, string? ticketCode)
    {
        var code = (ticketCode ?? "").Trim();
        if (code.Length == 0) return new(false, "Vui lòng nhập hoặc quét mã vé.");

        var t = await _db.Tickets.AsNoTracking()
            .Where(x => x.TicketCode == code)
            .Select(x => new
            {
                x.Id,
                x.Status,
                x.CheckedInAt,
                TypeName = x.TicketType.Name,
                EventId = x.Order.EventId,
                Title = x.Order.Event.Title,
                Start = x.Order.Event.StartTime,
                End = x.Order.Event.EndTime,
                EventStatus = x.Order.Event.Status,
                OrderStatus = x.Order.Status,
                Buyer = x.Order.Buyer.FullName
            })
            .FirstOrDefaultAsync();

        if (t == null) return new(false, "Mã vé không tồn tại.");

        var assigned = await _db.Events.AnyAsync(e => e.Id == t.EventId && e.StaffAssignments.Any(s => s.StaffId == staffId));
        if (!assigned) return new(false, "Vé này không thuộc sự kiện bạn được phân công.", t.Title);

        if (t.EventStatus != EventStatus.Published) return new(false, "Sự kiện đã bị hủy hoặc không còn hoạt động.", t.Title);
        if (t.OrderStatus != OrderStatus.Paid || t.Status == TicketStatus.Cancelled)
            return new(false, "Vé không hợp lệ (đơn đã hủy hoặc chưa thanh toán).", t.Title, t.TypeName, t.Buyer);
        if (t.Status == TicketStatus.Used)
            return new(false, $"Vé đã được sử dụng lúc {t.CheckedInAt:HH:mm dd/MM/yyyy}.", t.Title, t.TypeName, t.Buyer);

        var now = DateTime.Now;
        if (now < t.Start.AddHours(-2)) return new(false, $"Chưa đến giờ soát vé (mở từ {t.Start.AddHours(-2):HH:mm dd/MM}).", t.Title);
        if (now > t.End) return new(false, "Sự kiện đã kết thúc.", t.Title);

        // Cập nhật nguyên tử: hai thiết bị quét cùng lúc thì chỉ một bên thành công
        var n = await _db.Tickets
            .Where(x => x.Id == t.Id && x.Status == TicketStatus.Active)
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.Status, TicketStatus.Used)
                .SetProperty(x => x.CheckedInAt, now)
                .SetProperty(x => x.CheckedInBy, (int?)staffId));

        return n == 0
            ? new(false, "Vé vừa được soát bởi thiết bị khác.", t.Title, t.TypeName, t.Buyer)
            : new(true, "Soát vé thành công. Cho khách vào.", t.Title, t.TypeName, t.Buyer);
    }
}
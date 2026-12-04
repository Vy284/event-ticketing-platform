using Checkout.Data;
using Checkout.Models.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Checkout.Services;

// Status: valid | already_used | invalid | wrong_event | cancelled | outside_window | forbidden
public record CheckInResult(string Status, bool Ok, string Message,
    string? EventTitle = null, string? TicketType = null, string? Buyer = null, DateTime? CheckedInAt = null);

public interface ICheckInService
{
    Task<CheckInResult> CheckInAsync(int staffId, string? ticketCode, int? selectedEventId);
}

public class CheckInService : ICheckInService
{
    private readonly ApplicationDbContext _db;
    private readonly BookingOptions _opt;

    public CheckInService(ApplicationDbContext db, IOptions<BookingOptions> opt)
    {
        _db = db; _opt = opt.Value;
    }

    private static CheckInResult Fail(string status, string message, string? title = null,
        string? type = null, string? buyer = null, DateTime? at = null) =>
        new(status, false, message, title, type, buyer, at);

    public async Task<CheckInResult> CheckInAsync(int staffId, string? ticketCode, int? selectedEventId)
    {
        var code = (ticketCode ?? "").Trim();
        if (code.Length == 0) return Fail("invalid", "Vui lòng nhập hoặc quét mã vé.");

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

        if (t == null) return Fail("invalid", "Mã vé không tồn tại.");

        // Staff phải được gán cho sự kiện của vé (không tiết lộ thông tin vé nếu không)
        var assigned = await _db.Events.AnyAsync(e => e.Id == t.EventId
                                                      && e.StaffAssignments.Any(s => s.StaffId == staffId));
        if (!assigned) return Fail("forbidden", "Bạn không được phân công soát vé cho sự kiện của vé này.");

        if (selectedEventId.HasValue && selectedEventId.Value != t.EventId)
            return Fail("wrong_event", $"Vé thuộc sự kiện khác: {t.Title}.", t.Title, t.TypeName, t.Buyer);

        if (t.EventStatus != EventStatus.Published || t.OrderStatus != OrderStatus.Paid || t.Status == TicketStatus.Cancelled)
            return Fail("cancelled", "Vé đã bị hủy hoặc sự kiện không còn hoạt động.", t.Title, t.TypeName, t.Buyer);

        if (t.Status == TicketStatus.Used)
            return Fail("already_used", $"Vé đã được dùng lúc {t.CheckedInAt:HH:mm dd/MM/yyyy}.",
                t.Title, t.TypeName, t.Buyer, t.CheckedInAt);

        var now = DateTime.Now;
        var opens = t.Start.AddHours(-_opt.CheckInOpenBeforeHours);
        if (now < opens)
            return Fail("outside_window", $"Chưa đến giờ soát vé (mở từ {opens:HH:mm dd/MM}).", t.Title, t.TypeName, t.Buyer);
        if (now > t.End)
            return Fail("outside_window", "Sự kiện đã kết thúc, không còn soát vé.", t.Title, t.TypeName, t.Buyer);

        // Cập nhật nguyên tử: hai thiết bị quét cùng lúc thì chỉ một bên thành công
        var n = await _db.Tickets
            .Where(x => x.Id == t.Id && x.Status == TicketStatus.Active)
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.Status, TicketStatus.Used)
                .SetProperty(x => x.CheckedInAt, now)
                .SetProperty(x => x.CheckedInBy, (int?)staffId));

        if (n == 0)
        {
            var at = await _db.Tickets.AsNoTracking().Where(x => x.Id == t.Id)
                .Select(x => x.CheckedInAt).FirstOrDefaultAsync();
            return Fail("already_used", "Vé vừa được soát bởi thiết bị khác.", t.Title, t.TypeName, t.Buyer, at);
        }

        return new CheckInResult("valid", true, "Hợp lệ. Cho khách vào.", t.Title, t.TypeName, t.Buyer, now);
    }
}
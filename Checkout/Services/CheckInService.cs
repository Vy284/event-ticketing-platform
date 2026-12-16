using Checkout.Data;
using Checkout.Models.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Checkout.Services;

public class AssignedEventRow
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Location { get; set; } = string.Empty;
    public DateTime StartTime { get; set; }
    public DateTime EndTime { get; set; }
}

public class CheckInRequest
{
    public int? EventId { get; set; }
    public string? TicketCode { get; set; }
}

public record CheckInResultDto(
    bool Ok,
    string Status,
    string Message,
    string? EventTitle = null,
    string? TicketType = null,
    string? Buyer = null,
    DateTime? CheckedInAt = null);

public interface ICheckInService
{
    Task<List<AssignedEventRow>> GetAssignedEventsAsync(int staffId);
    Task<CheckInResultDto> CheckInAsync(int staffId, CheckInRequest req);
}

public class CheckInService : ICheckInService
{
    private readonly ApplicationDbContext _db;
    private readonly BookingOptions _opt;

    public CheckInService(ApplicationDbContext db, IOptions<BookingOptions> opt)
    {
        _db = db; _opt = opt.Value;
    }

    public Task<List<AssignedEventRow>> GetAssignedEventsAsync(int staffId)
    {
        return _db.Events.AsNoTracking()
            .Where(e => e.Status == EventStatus.Published
                        && e.StaffAssignments.Any(s => s.StaffId == staffId))
            .OrderByDescending(e => e.StartTime)
            .Select(e => new AssignedEventRow
            {
                Id = e.Id,
                Title = e.Title,
                Location = e.Location,
                StartTime = e.StartTime,
                EndTime = e.EndTime
            })
            .ToListAsync();
    }

    public async Task<CheckInResultDto> CheckInAsync(int staffId, CheckInRequest req)
    {
        if (!req.EventId.HasValue || req.EventId.Value <= 0)
            return new(false, "invalid", "Vui lòng chọn sự kiện đang soát vé.");

        var selectedEventId = req.EventId.Value;
        var assignedSelected = await _db.EventStaff.AsNoTracking()
            .AnyAsync(s => s.EventId == selectedEventId && s.StaffId == staffId);
        if (!assignedSelected)
            return new(false, "forbidden", "Bạn không được phân công soát vé cho sự kiện này.");

        var code = (req.TicketCode ?? "").Trim();
        if (code.Length == 0)
            return new(false, "invalid", "Vui lòng nhập hoặc quét mã vé.");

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

        if (t == null)
            return new(false, "invalid", "Mã vé không tồn tại.");

        // Nếu vé thuộc sự kiện khác với sự kiện Staff đang chọn
        if (t.EventId != selectedEventId)
        {
            var assignedTicketEvent = await _db.EventStaff.AsNoTracking()
                .AnyAsync(s => s.EventId == t.EventId && s.StaffId == staffId);
            if (!assignedTicketEvent)
                return new(false, "forbidden", "Vé này thuộc sự kiện bạn không được phân công.");

            return new(false, "wrong_event", $"Vé này thuộc sự kiện \"{t.Title}\", không khớp sự kiện đang chọn.");
        }

        if (t.EventStatus != EventStatus.Published)
            return new(false, "cancelled", "Sự kiện đã bị hủy hoặc không còn hoạt động.", t.Title);

        if (t.OrderStatus != OrderStatus.Paid || t.Status == TicketStatus.Cancelled)
            return new(false, "cancelled", "Vé không hợp lệ (đơn đã hủy hoặc chưa thanh toán).", t.Title, t.TypeName, t.Buyer);

        if (t.Status == TicketStatus.Used)
            return new(false, "already_used", $"Vé đã được sử dụng lúc {t.CheckedInAt:HH:mm dd/MM/yyyy}.", t.Title, t.TypeName, t.Buyer, t.CheckedInAt);

        var now = DateTime.Now;

        // Chỉ soát vé trong khung giờ: từ N giờ trước khi bắt đầu đến khi sự kiện kết thúc
        var opens = t.Start.AddHours(-_opt.CheckInOpenBeforeHours);
        if (now < opens)
            return new(false, "outside_window", $"Chưa đến giờ soát vé (mở từ {opens:HH:mm dd/MM/yyyy}).", t.Title, t.TypeName, t.Buyer);
        if (now > t.End)
            return new(false, "outside_window", "Sự kiện đã kết thúc, không còn soát vé.", t.Title, t.TypeName, t.Buyer);

        // Cập nhật nguyên tử: hai thiết bị quét cùng lúc thì chỉ một bên thành công
        var n = await _db.Tickets
            .Where(x => x.Id == t.Id && x.Status == TicketStatus.Active)
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.Status, TicketStatus.Used)
                .SetProperty(x => x.CheckedInAt, now)
                .SetProperty(x => x.CheckedInBy, (int?)staffId));

        return n == 0
            ? new(false, "already_used", "Vé vừa được soát bởi thiết bị khác.", t.Title, t.TypeName, t.Buyer)
            : new(true, "valid", "Soát vé thành công. Mời khách vào cổng!", t.Title, t.TypeName, t.Buyer, now);
    }
}
using Checkout.Data;
using Checkout.Models.Common;
using Checkout.Models.Entities;
using Checkout.Models.Enums;
using Checkout.Models.ViewModels.MyEvents;
using Microsoft.EntityFrameworkCore;

namespace Checkout.Services;

// Một nơi duy nhất kiểm tra "sự kiện này có phải của người đăng nhập không"
public interface IEventOwnershipService
{
    Task<Event?> GetOwnedEventAsync(int eventId, int userId);
}

public class EventOwnershipService : IEventOwnershipService
{
    private readonly ApplicationDbContext _db;
    public EventOwnershipService(ApplicationDbContext db) => _db = db;

    public Task<Event?> GetOwnedEventAsync(int eventId, int userId) =>
        _db.Events.Include(e => e.TicketTypes)
            .FirstOrDefaultAsync(e => e.Id == eventId && e.OrganizerId == userId);
}

public interface IMyEventService
{
    Task<PagedResult<MyEventListItemViewModel>> ListAsync(int userId, EventStatus? status, int page);
    Task<EventFormViewModel?> GetFormAsync(int userId, int eventId);
    Task<int?> SaveAsync(int userId, EventFormViewModel vm, string? newBannerUrl);
    Task<(bool Ok, string? Error)> SubmitAsync(int userId, int eventId);
    Task<(bool Ok, string? Error)> CancelAsync(int userId, int eventId);
}

public class MyEventService : IMyEventService
{
    private readonly ApplicationDbContext _db;
    private readonly IEventOwnershipService _owner;
    private readonly IOrderService _orders;
    private readonly IEmailService _email;
    private readonly ILogger<MyEventService> _log;

    public MyEventService(ApplicationDbContext db, IEventOwnershipService owner,
        IOrderService orders, IEmailService email, ILogger<MyEventService> log)
    {
        _db = db; _owner = owner; _orders = orders; _email = email; _log = log;
    }

    public async Task<PagedResult<MyEventListItemViewModel>> ListAsync(int userId, EventStatus? status, int page)
    {
        var q = _db.Events.AsNoTracking().Where(e => e.OrganizerId == userId);
        if (status.HasValue)
        {
            var st = status.Value;
            q = q.Where(e => e.Status == st);
        }

        return await q.OrderByDescending(e => e.CreatedAt).ThenByDescending(e => e.Id)
            .Select(e => new MyEventListItemViewModel
            {
                Id = e.Id,
                Title = e.Title,
                BannerUrl = e.BannerUrl,
                Location = e.Location,
                StartTime = e.StartTime,
                Status = e.Status,
                RejectionReason = e.RejectionReason,
                Total = e.TicketTypes.Sum(t => t.TotalQuantity),
                Sold = e.TicketTypes.Sum(t => t.TotalQuantity - t.AvailableQuantity)
            })
            .ToPagedResultAsync(page, 10);
    }

    public async Task<EventFormViewModel?> GetFormAsync(int userId, int eventId)
    {
        var ev = await _owner.GetOwnedEventAsync(eventId, userId);
        if (ev == null) return null;

        return new EventFormViewModel
        {
            Id = ev.Id,
            Title = ev.Title,
            Description = ev.Description,
            CategoryId = ev.CategoryId,
            Location = ev.Location,
            StartTime = ev.StartTime,
            EndTime = ev.EndTime,
            BannerUrl = ev.BannerUrl,
            Status = ev.Status,
            RejectionReason = ev.RejectionReason,
            TicketTypes = ev.TicketTypes.OrderBy(t => t.Id).Select(t => new TicketTypeFormViewModel
            {
                Name = t.Name,
                Price = t.Price,
                TotalQuantity = t.TotalQuantity,
                SaleStartTime = t.SaleStartTime,
                SaleEndTime = t.SaleEndTime
            }).ToList()
        };
    }

    // Trả về Id sự kiện, hoặc null nếu không phải chủ / không còn được sửa
    public async Task<int?> SaveAsync(int userId, EventFormViewModel vm, string? newBannerUrl)
    {
        Event ev;
        if (vm.Id == null)
        {
            ev = new Event { OrganizerId = userId, Status = EventStatus.Draft, CreatedAt = DateTime.Now };
            _db.Events.Add(ev);
        }
        else
        {
            var owned = await _owner.GetOwnedEventAsync(vm.Id.Value, userId);
            if (owned == null) return null;
            // Chỉ Draft/Rejected mới sửa được (Published thì chỉ hủy được)
            if (owned.Status != EventStatus.Draft && owned.Status != EventStatus.Rejected) return null;
            ev = owned;
            // Sự kiện chưa mở bán nên chưa có đơn: thay mới toàn bộ loại vé cho đơn giản
            _db.TicketTypes.RemoveRange(ev.TicketTypes.ToList());
        }

        ev.Title = vm.Title.Trim();
        ev.Description = vm.Description.Trim();
        ev.CategoryId = vm.CategoryId;
        ev.Location = vm.Location.Trim();
        ev.StartTime = vm.StartTime!.Value;
        ev.EndTime = vm.EndTime!.Value;
        if (newBannerUrl != null) ev.BannerUrl = newBannerUrl;

        foreach (var t in vm.TicketTypes)
        {
            _db.TicketTypes.Add(new TicketType
            {
                Event = ev,
                Name = t.Name.Trim(),
                Price = t.Price,
                TotalQuantity = t.TotalQuantity,
                AvailableQuantity = t.TotalQuantity,
                SaleStartTime = t.SaleStartTime!.Value,
                SaleEndTime = t.SaleEndTime!.Value
            });
        }

        await _db.SaveChangesAsync();
        return ev.Id;
    }

    public async Task<(bool Ok, string? Error)> SubmitAsync(int userId, int eventId)
    {
        var ev = await _owner.GetOwnedEventAsync(eventId, userId);
        if (ev == null) return (false, "Không tìm thấy sự kiện.");
        if (ev.Status != EventStatus.Draft && ev.Status != EventStatus.Rejected)
            return (false, "Chỉ gửi duyệt được sự kiện ở trạng thái Nháp hoặc Bị từ chối.");
        if (ev.TicketTypes.Count == 0) return (false, "Sự kiện cần ít nhất 1 loại vé.");
        if (ev.StartTime <= DateTime.Now) return (false, "Thời gian bắt đầu đã qua, hãy sửa lại trước khi gửi.");

        ev.Status = EventStatus.Pending;
        ev.RejectionReason = null;
        await _db.SaveChangesAsync();
        return (true, null);
    }

    public async Task<(bool Ok, string? Error)> CancelAsync(int userId, int eventId)
    {
        var ev = await _owner.GetOwnedEventAsync(eventId, userId);
        if (ev == null) return (false, "Không tìm thấy sự kiện.");
        if (ev.Status != EventStatus.Published) return (false, "Chỉ hủy được sự kiện đang công khai.");

        // 1) Hủy mọi đơn và vé (M2)  2) Đổi trạng thái  3) Gửi mail báo hủy (M1)
        var affectedOrderIds = await _orders.CancelOrdersByEventAsync(eventId);

        ev.Status = EventStatus.Cancelled;
        ev.CancelledAt = DateTime.Now;
        await _db.SaveChangesAsync();

        try { await _email.SendEventCancelledAsync(affectedOrderIds); }
        catch (Exception ex) { _log.LogError(ex, "Gửi mail hủy sự kiện {EventId} lỗi", eventId); }

        return (true, null);
    }
}
using Checkout.Data;
using Checkout.Models.Common;
using Checkout.Models.Entities;
using Checkout.Models.Enums;
using Checkout.Models.ViewModels.Events;
using Checkout.Models.ViewModels.MyEvents;
using Microsoft.EntityFrameworkCore;

namespace Checkout.Services;

public record EventActionResult(bool Ok, bool Forbidden = false, string? Error = null);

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
    Task<MyEventDetailViewModel?> GetDetailAsync(int userId, int eventId);
    Task<EventFormViewModel?> GetFormAsync(int userId, int eventId);
    Task<int?> SaveAsync(int userId, EventFormViewModel vm, string? newBannerUrl);
    Task<EventActionResult> SubmitAsync(int userId, int eventId);
    Task<EventActionResult> CancelAsync(int userId, int eventId);

    // Gán / gỡ Staff cho sự kiện
    Task<EventActionResult> AddStaffToEventAsync(int userId, int eventId, int staffId);
    Task<EventActionResult> RemoveStaffFromEventAsync(int userId, int eventId, int staffId);

    // Quản lý tài khoản Staff của BTC
    Task<StaffManagementViewModel> GetStaffManagementAsync(int userId, string? keyword, int? eventId);
    Task<EventActionResult> CreateStaffAsync(int userId, CreateStaffByClientViewModel vm);
    Task<EventActionResult> ToggleStaffActiveAsync(int userId, int staffId);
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

    public async Task<MyEventDetailViewModel?> GetDetailAsync(int userId, int eventId)
    {
        var vm = await _db.Events.AsNoTracking()
            .Where(e => e.Id == eventId && e.OrganizerId == userId)
            .Select(e => new MyEventDetailViewModel
            {
                Id = e.Id,
                Title = e.Title,
                Description = e.Description,
                BannerUrl = e.BannerUrl,
                Location = e.Location,
                CategoryName = e.Category.Name,
                StartTime = e.StartTime,
                EndTime = e.EndTime,
                Status = e.Status,
                RejectionReason = e.RejectionReason,
                CreatedAt = e.CreatedAt,
                CancelledAt = e.CancelledAt,
                TicketTypes = e.TicketTypes.OrderBy(t => t.Id).Select(t => new MyEventTicketTypeDetailViewModel
                {
                    Id = t.Id,
                    Name = t.Name,
                    Price = t.Price,
                    TotalQuantity = t.TotalQuantity,
                    AvailableQuantity = t.AvailableQuantity,
                    SaleStartTime = t.SaleStartTime,
                    SaleEndTime = t.SaleEndTime
                }).ToList(),
                AssignedStaff = e.StaffAssignments
                    .OrderByDescending(s => s.AssignedAt)
                    .Select(s => new EventStaffItemViewModel
                    {
                        StaffId = s.StaffId,
                        FullName = s.Staff.FullName,
                        Email = s.Staff.Email,
                        AvatarUrl = s.Staff.AvatarUrl,
                        IsActive = s.Staff.IsActive,
                        AssignedAt = s.AssignedAt
                    }).ToList()
            })
            .FirstOrDefaultAsync();

        if (vm == null) return null;

        var assignedIds = vm.AssignedStaff.Select(s => s.StaffId).ToHashSet();
        vm.AvailableStaff = await _db.Users.AsNoTracking()
            .Where(u => u.Role == UserRole.Staff && u.OwnerClientId == userId && u.IsActive && !assignedIds.Contains(u.Id))
            .OrderBy(u => u.FullName)
            .Select(u => new EventStaffItemViewModel
            {
                StaffId = u.Id,
                FullName = u.FullName,
                Email = u.Email,
                AvatarUrl = u.AvatarUrl,
                IsActive = u.IsActive
            })
            .ToListAsync();

        return vm;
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

    public async Task<int?> SaveAsync(int userId, EventFormViewModel vm, string? newBannerUrl)
    {
        if (!await _db.Categories.AnyAsync(c => c.Id == vm.CategoryId))
            return null;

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
            if (owned.Status != EventStatus.Draft && owned.Status != EventStatus.Rejected) return null;
            ev = owned;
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

    public async Task<EventActionResult> SubmitAsync(int userId, int eventId)
    {
        var ev = await _owner.GetOwnedEventAsync(eventId, userId);
        if (ev == null) return new(false, Forbidden: true);
        if (ev.Status != EventStatus.Draft && ev.Status != EventStatus.Rejected)
            return new(false, Error: "Chỉ gửi duyệt được sự kiện ở trạng thái Nháp hoặc Bị từ chối.");
        if (ev.TicketTypes.Count == 0)
            return new(false, Error: "Sự kiện cần ít nhất 1 loại vé.");
        if (ev.StartTime <= DateTime.Now)
            return new(false, Error: "Thời gian bắt đầu đã qua, hãy sửa lại trước khi gửi.");

        ev.Status = EventStatus.Pending;
        ev.RejectionReason = null;
        await _db.SaveChangesAsync();
        return new(true);
    }

    public async Task<EventActionResult> CancelAsync(int userId, int eventId)
    {
        var ev = await _owner.GetOwnedEventAsync(eventId, userId);
        if (ev == null) return new(false, Forbidden: true);
        if (ev.Status != EventStatus.Published)
            return new(false, Error: "Chỉ hủy được sự kiện đang công khai.");

        var now = DateTime.Now;
        // 1) Đổi trạng thái sự kiện trước bằng cập nhật nguyên tử để chặn đơn đặt vé phát sinh
        var affected = await _db.Events
            .Where(e => e.Id == eventId && e.OrganizerId == userId && e.Status == EventStatus.Published)
            .ExecuteUpdateAsync(s => s
                .SetProperty(e => e.Status, EventStatus.Cancelled)
                .SetProperty(e => e.CancelledAt, now));

        if (affected == 0)
            return new(false, Error: "Sự kiện đã được xử lý trước đó.");

        // 2) Hủy mọi đơn và vé liên quan (M2)  3) Gửi mail báo hủy (M1)
        var affectedOrderIds = await _orders.CancelOrdersByEventAsync(eventId);

        try { await _email.SendEventCancelledAsync(affectedOrderIds); }
        catch (Exception ex) { _log.LogError(ex, "Gửi mail hủy sự kiện {EventId} lỗi", eventId); }

        return new(true);
    }

    // ============ GÁN / GỠ STAFF CHO SỰ KIỆN ============
    public async Task<EventActionResult> AddStaffToEventAsync(int userId, int eventId, int staffId)
    {
        var ev = await _owner.GetOwnedEventAsync(eventId, userId);
        if (ev == null) return new(false, Forbidden: true);
        if (ev.Status == EventStatus.Cancelled)
            return new(false, Error: "Không thể phân công nhân viên cho sự kiện đã hủy.");

        var staff = await _db.Users.AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == staffId && u.Role == UserRole.Staff && u.OwnerClientId == userId);
        if (staff == null)
            return new(false, Error: "Nhân viên không hợp lệ hoặc không thuộc quyền quản lý của bạn.");
        if (!staff.IsActive)
            return new(false, Error: "Tài khoản nhân viên này đang bị khóa.");

        var exists = await _db.EventStaff.AnyAsync(es => es.EventId == eventId && es.StaffId == staffId);
        if (exists)
            return new(false, Error: "Nhân viên này đã được gán vào sự kiện.");

        _db.EventStaff.Add(new EventStaff
        {
            EventId = eventId,
            StaffId = staffId,
            AssignedAt = DateTime.Now
        });
        await _db.SaveChangesAsync();
        return new(true);
    }

    public async Task<EventActionResult> RemoveStaffFromEventAsync(int userId, int eventId, int staffId)
    {
        var ev = await _owner.GetOwnedEventAsync(eventId, userId);
        if (ev == null) return new(false, Forbidden: true);

        await _db.EventStaff
            .Where(es => es.EventId == eventId && es.StaffId == staffId)
            .ExecuteDeleteAsync();

        return new(true);
    }

    // ============ QUẢN LÝ TÀI KHOẢN STAFF CỦA BTC ============
    public async Task<StaffManagementViewModel> GetStaffManagementAsync(int userId, string? keyword, int? eventId)
    {
        var q = _db.Users.AsNoTracking()
            .Where(u => u.Role == UserRole.Staff && u.OwnerClientId == userId);

        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var kw = keyword.Trim();
            q = q.Where(u => u.FullName.Contains(kw) || u.Email.Contains(kw));
        }

        if (eventId.HasValue)
        {
            var eid = eventId.Value;
            q = q.Where(u => _db.EventStaff.Any(es => es.StaffId == u.Id && es.EventId == eid));
        }

        var list = await q.OrderByDescending(u => u.CreatedAt).ThenByDescending(u => u.Id)
            .Select(u => new StaffRowViewModel
            {
                Id = u.Id,
                FullName = u.FullName,
                Email = u.Email,
                AvatarUrl = u.AvatarUrl,
                IsActive = u.IsActive,
                CreatedAt = u.CreatedAt,
                AssignedEventTitles = _db.EventStaff
                    .Where(es => es.StaffId == u.Id)
                    .OrderBy(es => es.Event.StartTime)
                    .Select(es => es.Event.Title)
                    .ToList()
            })
            .ToListAsync();

        var myEvents = await _db.Events.AsNoTracking()
            .Where(e => e.OrganizerId == userId && e.Status != EventStatus.Cancelled)
            .OrderByDescending(e => e.CreatedAt)
            .Select(e => new CategoryOptionViewModel { Id = e.Id, Name = e.Title })
            .ToListAsync();

        return new StaffManagementViewModel
        {
            Keyword = keyword,
            EventId = eventId,
            StaffList = list,
            MyEvents = myEvents
        };
    }

    public async Task<EventActionResult> CreateStaffAsync(int userId, CreateStaffByClientViewModel vm)
    {
        var emailNorm = vm.Email.Trim().ToLowerInvariant();
        if (await _db.Users.AnyAsync(u => u.Email.ToLower() == emailNorm))
            return new(false, Error: "Email này đã tồn tại trong hệ thống.");

        var staff = new User
        {
            FullName = vm.FullName.Trim(),
            Email = vm.Email.Trim(),
            PasswordHash = PasswordHelper.Hash(vm.Password),
            Role = UserRole.Staff,
            OwnerClientId = userId,
            IsActive = true,
            CreatedAt = DateTime.Now
        };
        _db.Users.Add(staff);
        await _db.SaveChangesAsync();

        if (vm.AssignEventId.HasValue)
        {
            var validEv = await _db.Events.AnyAsync(e =>
                e.Id == vm.AssignEventId.Value && e.OrganizerId == userId && e.Status != EventStatus.Cancelled);
            if (validEv)
            {
                _db.EventStaff.Add(new EventStaff
                {
                    EventId = vm.AssignEventId.Value,
                    StaffId = staff.Id,
                    AssignedAt = DateTime.Now
                });
                await _db.SaveChangesAsync();
            }
        }

        return new(true);
    }

    public async Task<EventActionResult> ToggleStaffActiveAsync(int userId, int staffId)
    {
        var staff = await _db.Users
            .FirstOrDefaultAsync(u => u.Id == staffId && u.Role == UserRole.Staff && u.OwnerClientId == userId);
        if (staff == null) return new(false, Forbidden: true);

        staff.IsActive = !staff.IsActive;
        await _db.SaveChangesAsync();
        return new(true);
    }
}
using Checkout.Data;
using Checkout.Models.Entities;
using Checkout.Models.Enums;
using Checkout.Models.ViewModels.MyEvents;
using Microsoft.EntityFrameworkCore;

namespace Checkout.Services;

public interface IEventStaffService
{
    Task<AssignStaffViewModel?> GetAsync(int userId, int eventId);
    Task<(bool Ok, string? Error)> AddAsync(int userId, int eventId, int staffId);
    Task<(bool Ok, string? Error)> RemoveAsync(int userId, int eventId, int staffId);
}

public class EventStaffService : IEventStaffService
{
    private readonly ApplicationDbContext _db;
    private readonly IEventOwnershipService _owner;

    public EventStaffService(ApplicationDbContext db, IEventOwnershipService owner)
    {
        _db = db; _owner = owner;
    }

    public async Task<AssignStaffViewModel?> GetAsync(int userId, int eventId)
    {
        var ev = await _owner.GetOwnedEventAsync(eventId, userId);
        if (ev == null) return null;

        var assignedIds = await _db.EventStaff.AsNoTracking()
            .Where(s => s.EventId == eventId).Select(s => s.StaffId).ToListAsync();

        var mine = await _db.Users.AsNoTracking()
            .Where(u => u.Role == UserRole.Staff && u.OwnerClientId == userId)
            .OrderBy(u => u.FullName)
            .Select(u => new StaffRowViewModel { Id = u.Id, FullName = u.FullName, Email = u.Email, IsActive = u.IsActive })
            .ToListAsync();

        return new AssignStaffViewModel
        {
            EventId = ev.Id,
            Title = ev.Title,
            HasAnyStaff = mine.Count > 0,
            Assigned = mine.Where(m => assignedIds.Contains(m.Id)).ToList(),
            Available = mine.Where(m => m.IsActive && !assignedIds.Contains(m.Id)).ToList()
        };
    }

    public async Task<(bool Ok, string? Error)> AddAsync(int userId, int eventId, int staffId)
    {
        var ev = await _owner.GetOwnedEventAsync(eventId, userId);
        if (ev == null) return (false, "Không tìm thấy sự kiện.");
        if (ev.Status == EventStatus.Cancelled) return (false, "Sự kiện đã hủy, không gán Staff được.");

        var staff = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == staffId);
        if (staff == null || staff.Role != UserRole.Staff || staff.OwnerClientId != userId)
            return (false, "Chỉ gán được Staff thuộc quyền quản lý của bạn.");
        if (!staff.IsActive) return (false, "Tài khoản Staff này đang bị khóa.");

        if (await _db.EventStaff.AnyAsync(s => s.EventId == eventId && s.StaffId == staffId))
            return (false, "Staff này đã được gán cho sự kiện.");

        _db.EventStaff.Add(new EventStaff { EventId = eventId, StaffId = staffId });
        await _db.SaveChangesAsync();
        return (true, null);
    }

    public async Task<(bool Ok, string? Error)> RemoveAsync(int userId, int eventId, int staffId)
    {
        var ev = await _owner.GetOwnedEventAsync(eventId, userId);
        if (ev == null) return (false, "Không tìm thấy sự kiện.");

        var n = await _db.EventStaff.Where(s => s.EventId == eventId && s.StaffId == staffId).ExecuteDeleteAsync();
        return n > 0 ? (true, null) : (false, "Staff này chưa được gán cho sự kiện.");
    }
}
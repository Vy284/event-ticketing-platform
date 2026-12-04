using Checkout.Data;
using Checkout.Models.Enums;
using Checkout.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Checkout.Controllers;

[Authorize(Roles = "Staff")]
public class CheckInController : Controller
{
    private readonly ApplicationDbContext _db;
    public CheckInController(ApplicationDbContext db) => _db = db;

    public async Task<IActionResult> Index()
    {
        var uid = User.GetUserId()!.Value;
        var now = DateTime.Now;
        var events = await _db.Events.AsNoTracking()
            .Where(e => e.Status == EventStatus.Published && e.EndTime > now
                        && e.StaffAssignments.Any(s => s.StaffId == uid))
            .OrderBy(e => e.StartTime)
            .Select(e => new AssignedEventRow
            {
                Id = e.Id,
                Title = e.Title,
                Location = e.Location,
                StartTime = e.StartTime,
                EndTime = e.EndTime
            })
            .ToListAsync();
        return View(events);
    }
}

public class AssignedEventRow
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Location { get; set; } = string.Empty;
    public DateTime StartTime { get; set; }
    public DateTime EndTime { get; set; }
}
using Checkout.Data;
using Checkout.Models.Common;
using Checkout.Models.Enums;
using Checkout.Areas.Admin.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Checkout.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Policy = "AdminOnly")]
public class EventsController : Controller
{
    private readonly ApplicationDbContext _db;
    public EventsController(ApplicationDbContext db) => _db = db;

    public IActionResult Index() => RedirectToAction(nameof(Pending));

    public async Task<IActionResult> Pending(int page = 1)
    {
        var result = await _db.Events.AsNoTracking()
            .Where(e => e.Status == EventStatus.Pending)
            .OrderBy(e => e.CreatedAt).ThenBy(e => e.Id)
            .Select(e => new EventApprovalViewModel
            {
                Id = e.Id,
                Title = e.Title,
                Description = e.Description,
                BannerUrl = e.BannerUrl,
                Location = e.Location,
                CategoryName = e.Category.Name,
                OrganizerName = e.Organizer.FullName,
                StartTime = e.StartTime,
                EndTime = e.EndTime,
                Tickets = e.TicketTypes.OrderBy(t => t.Id).Select(t => new ApprovalTicketViewModel
                {
                    Name = t.Name,
                    Price = t.Price,
                    TotalQuantity = t.TotalQuantity
                }).ToList()
            })
            .ToPagedResultAsync(page, 10);

        return View(result);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Approve(int id)
    {
        var now = DateTime.Now;
        var n = await _db.Events
            .Where(e => e.Id == id && e.Status == EventStatus.Pending && e.StartTime > now)
            .ExecuteUpdateAsync(s => s
                .SetProperty(e => e.Status, EventStatus.Published)
                .SetProperty(e => e.RejectionReason, (string?)null));

        TempData[n > 0 ? "Success" : "Error"] = n > 0
            ? "Đã duyệt sự kiện, sự kiện đã được công khai."
            : "Không duyệt được: sự kiện không còn chờ duyệt hoặc đã quá giờ bắt đầu. Hãy từ chối kèm lý do.";
        return RedirectToAction(nameof(Pending));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Reject(int id, string? reason)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            TempData["Error"] = "Bắt buộc nhập lý do khi từ chối.";
            return RedirectToAction(nameof(Pending));
        }

        var text = reason.Trim();
        var n = await _db.Events.Where(e => e.Id == id && e.Status == EventStatus.Pending)
            .ExecuteUpdateAsync(s => s
                .SetProperty(e => e.Status, EventStatus.Rejected)
                .SetProperty(e => e.RejectionReason, text));

        TempData[n > 0 ? "Success" : "Error"] = n > 0 ? "Đã từ chối sự kiện." : "Sự kiện không còn ở trạng thái chờ duyệt.";
        return RedirectToAction(nameof(Pending));
    }
}
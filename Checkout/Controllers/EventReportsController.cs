using Checkout.Data;
using Checkout.Models.Common;
using Checkout.Models.Entities;
using Checkout.Models.Enums;
using Checkout.Models.ViewModels.Reports;
using Checkout.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Checkout.Controllers;

[Authorize(Roles = "Client")]
public class EventReportsController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly IEventOwnershipService _owner;

    public EventReportsController(ApplicationDbContext db, IEventOwnershipService owner)
    {
        _db = db;
        _owner = owner;
    }

    private static ReportHeaderViewModel Header(Event ev, string tab) => new()
    {
        EventId = ev.Id,
        Title = ev.Title,
        StartTime = ev.StartTime,
        Status = ev.Status,
        ActiveTab = tab
    };

    public async Task<IActionResult> Orders(int id, OrderStatus? status, int page = 1)
    {
        var ev = await _owner.GetOwnedEventAsync(id, User.GetUserId()!.Value);
        if (ev == null) return Forbid();

        var q = _db.Orders.AsNoTracking().Where(o => o.EventId == id);
        var paid = q.Where(o => o.Status == OrderStatus.Paid);

        var vm = new EventOrdersPageViewModel
        {
            Header = Header(ev, "orders"),
            StatusFilter = status,
            PaidOrders = await paid.CountAsync(),
            Revenue = await paid.SumAsync(o => (decimal?)o.TotalAmount) ?? 0
        };

        if (status.HasValue)
        {
            var st = status.Value;
            q = q.Where(o => o.Status == st);
        }

        vm.Result = await q.OrderByDescending(o => o.CreatedAt).ThenByDescending(o => o.Id)
            .Select(o => new EventOrderRowViewModel
            {
                OrderCode = o.OrderCode,
                BuyerName = o.Buyer.FullName,
                BuyerEmail = o.Buyer.Email,
                Status = o.Status,
                TotalAmount = o.TotalAmount,
                TicketCount = o.Items.Sum(i => i.Quantity),
                CreatedAt = o.CreatedAt,
                PaidAt = o.PaidAt
            })
            .ToPagedResultAsync(page, 20);

        return View(vm);
    }

    public async Task<IActionResult> Attendees(int id, string? keyword, int page = 1)
    {
        var ev = await _owner.GetOwnedEventAsync(id, User.GetUserId()!.Value);
        if (ev == null) return Forbid();

        var q = _db.Tickets.AsNoTracking()
            .Where(t => t.Order.EventId == id
                        && t.Order.Status == OrderStatus.Paid
                        && t.Status != TicketStatus.Cancelled);

        var vm = new EventAttendeesPageViewModel
        {
            Header = Header(ev, "attendees"),
            Keyword = keyword,
            Total = await q.CountAsync(),
            CheckedIn = await q.CountAsync(t => t.Status == TicketStatus.Used)
        };

        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var kw = keyword.Trim();
            q = q.Where(t => t.Order.Buyer.FullName.Contains(kw)
                             || t.Order.Buyer.Email.Contains(kw)
                             || t.TicketCode.Contains(kw));
        }

        vm.Result = await q.OrderBy(t => t.Order.Buyer.FullName).ThenBy(t => t.Id)
            .Select(t => new AttendeeRowViewModel
            {
                TicketCode = t.TicketCode,
                TicketTypeName = t.TicketType.Name,
                BuyerName = t.Order.Buyer.FullName,
                BuyerEmail = t.Order.Buyer.Email,
                Status = t.Status,
                CheckedInAt = t.CheckedInAt
            })
            .ToPagedResultAsync(page, 20);

        return View(vm);
    }
}
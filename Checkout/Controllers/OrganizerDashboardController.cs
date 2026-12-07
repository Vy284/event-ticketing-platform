using Checkout.Data;
using Checkout.Models.Enums;
using Checkout.Models.ViewModels.Reports;
using Checkout.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Checkout.Controllers;

[Authorize(Roles = "Client")]
[Route("Dashboard")]
public class OrganizerDashboardController : Controller
{
    private readonly ApplicationDbContext _db;
    public OrganizerDashboardController(ApplicationDbContext db) => _db = db;

    private int Me => User.GetUserId()!.Value;

    [HttpGet("")]
    public async Task<IActionResult> Index()
    {
        var me = Me;

        var paidOrders = _db.Orders.AsNoTracking()
            .Where(o => o.Status == OrderStatus.Paid && o.Event.OrganizerId == me);
        var tickets = _db.Tickets.AsNoTracking()
            .Where(t => t.Status != TicketStatus.Cancelled
                     && t.Order.Status == OrderStatus.Paid
                     && t.Order.Event.OrganizerId == me);

        var vm = new OrganizerDashboardViewModel
        {
            TotalRevenue = await paidOrders.SumAsync(o => (decimal?)o.TotalAmount) ?? 0,
            PaidOrders = await paidOrders.CountAsync(),
            Buyers = await paidOrders.Select(o => o.BuyerId).Distinct().CountAsync(),
            TicketsSold = await tickets.CountAsync(),
            TicketsCheckedIn = await tickets.CountAsync(t => t.Status == TicketStatus.Used),
            EventCount = await _db.Events.CountAsync(e => e.OrganizerId == me),
            Likes = await _db.EventLikes.CountAsync(l => l.Event.OrganizerId == me),
            Followers = await _db.OrganizerFollows.CountAsync(f => f.OrganizerId == me)
        };

        var perBuyer = await paidOrders.GroupBy(o => o.BuyerId).Select(g => g.Count()).ToListAsync();
        vm.ReturningBuyers = perBuyer.Count(c => c > 1);

        // 14 ngày gần nhất
        var from = DateTime.Today.AddDays(-13);
        var recentOrders = await paidOrders.Where(o => o.PaidAt >= from)
            .Select(o => new { o.PaidAt, o.TotalAmount }).ToListAsync();
        var recentTickets = await tickets.Where(t => t.Order.PaidAt >= from)
            .Select(t => t.Order.PaidAt).ToListAsync();

        for (var i = 0; i < 14; i++)
        {
            var day = from.AddDays(i);
            vm.DayLabels.Add(day.ToString("dd/MM"));
            vm.DayRevenue.Add(recentOrders.Where(x => x.PaidAt!.Value.Date == day).Sum(x => x.TotalAmount));
            vm.DayTickets.Add(recentTickets.Count(d => d!.Value.Date == day));
        }

        vm.ByType = await tickets
            .GroupBy(t => t.TicketType.Name)
            .Select(g => new DashboardNameCount { Name = g.Key, Count = g.Count() })
            .OrderByDescending(x => x.Count)
            .Take(8)
            .ToListAsync();

        vm.PerEvent = await _db.Events.AsNoTracking()
            .Where(e => e.OrganizerId == me)
            .OrderByDescending(e => e.StartTime)
            .Select(e => new DashboardEventRow
            {
                Id = e.Id,
                Title = e.Title,
                Status = e.Status,
                Start = e.StartTime,
                Capacity = e.TicketTypes.Sum(t => t.TotalQuantity),
                Sold = _db.Tickets.Count(t => t.Order.EventId == e.Id
                        && t.Order.Status == OrderStatus.Paid && t.Status != TicketStatus.Cancelled),
                CheckedIn = _db.Tickets.Count(t => t.Order.EventId == e.Id
                        && t.Order.Status == OrderStatus.Paid && t.Status == TicketStatus.Used),
                Revenue = _db.Orders.Where(o => o.EventId == e.Id && o.Status == OrderStatus.Paid)
                        .Sum(o => (decimal?)o.TotalAmount) ?? 0
            })
            .ToListAsync();

        return View(vm);
    }

    // Xuất danh sách người tham dự của một sự kiện (chỉ chủ sự kiện)
    [HttpGet("Export/Attendees/{eventId:int}")]
    public async Task<IActionResult> ExportAttendees(int eventId)
    {
        var me = Me;
        var title = await _db.Events.AsNoTracking()
            .Where(e => e.Id == eventId && e.OrganizerId == me)
            .Select(e => e.Title).FirstOrDefaultAsync();
        if (title == null) return Forbid();

        var list = await _db.Tickets.AsNoTracking()
            .Where(t => t.Order.EventId == eventId && t.Order.Status == OrderStatus.Paid)
            .OrderBy(t => t.Id)
            .Select(t => new
            {
                t.TicketCode,
                TypeName = t.TicketType.Name,
                BuyerName = t.Order.Buyer.FullName,
                BuyerEmail = t.Order.Buyer.Email,
                t.Order.OrderCode,
                t.Status,
                t.CheckedInAt
            }).ToListAsync();

        var bytes = ExcelHelper.Build("Người tham dự",
            new[] { "Mã vé", "Loại vé", "Người mua", "Email", "Mã đơn", "Trạng thái vé", "Giờ vào cổng" },
            list.Select(x => new object?[]
            {
                x.TicketCode, x.TypeName, x.BuyerName, x.BuyerEmail, x.OrderCode,
                StatusText(x.Status), x.CheckedInAt
            }));

        return File(bytes, ExcelHelper.ContentType, $"nguoi-tham-du-{eventId}-{DateTime.Now:yyyyMMdd-HHmm}.xlsx");
    }

    // Xuất doanh thu (các đơn đã thanh toán) của mọi sự kiện của tôi
    [HttpGet("Export/Sales")]
    public async Task<IActionResult> ExportSales()
    {
        var me = Me;
        var list = await _db.Orders.AsNoTracking()
            .Where(o => o.Status == OrderStatus.Paid && o.Event.OrganizerId == me)
            .OrderByDescending(o => o.PaidAt)
            .Select(o => new
            {
                o.OrderCode,
                EventTitle = o.Event.Title,
                BuyerName = o.Buyer.FullName,
                BuyerEmail = o.Buyer.Email,
                TicketCount = o.Tickets.Count(t => t.Status != TicketStatus.Cancelled),
                o.TotalAmount,
                o.PaidAt
            }).ToListAsync();

        var bytes = ExcelHelper.Build("Doanh thu",
            new[] { "Mã đơn", "Sự kiện", "Người mua", "Email", "Số vé", "Tổng tiền (đ)", "Thanh toán lúc" },
            list.Select(x => new object?[]
            {
                x.OrderCode, x.EventTitle, x.BuyerName, x.BuyerEmail, x.TicketCount, x.TotalAmount, x.PaidAt
            }));

        return File(bytes, ExcelHelper.ContentType, $"doanh-thu-{DateTime.Now:yyyyMMdd-HHmm}.xlsx");
    }

    private static string StatusText(TicketStatus s) => s switch
    {
        TicketStatus.Active => "Hợp lệ (chưa vào cổng)",
        TicketStatus.Used => "Đã sử dụng",
        _ => "Đã hủy"
    };
}
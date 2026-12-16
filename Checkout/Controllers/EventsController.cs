using Checkout.Data;
using Checkout.Models.Enums;
using Checkout.Models.ViewModels.Events;
using Checkout.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Checkout.Controllers;

[AllowAnonymous]
public class EventsController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly IEventService _events;
    private readonly IOrderService _orders;
    private readonly BookingOptions _opt;

    public EventsController(ApplicationDbContext db, IEventService events, IOrderService orders,
                            IOptions<BookingOptions> opt)
    {
        _db = db; _events = events; _orders = orders; _opt = opt.Value;
    }

    public async Task<IActionResult> Index([FromQuery] EventFilterViewModel filter)
    {
        var vm = new EventListPageViewModel
        {
            Filter = filter,
            Categories = await _events.GetCategoriesAsync(),
            Result = await _events.SearchAsync(filter, User.GetUserId())
        };
        return View(vm);
    }

    public async Task<IActionResult> List([FromQuery] EventFilterViewModel filter) =>
        PartialView("_EventGrid", await _events.SearchAsync(filter, User.GetUserId()));

    public async Task<IActionResult> Details(int id)
    {
        var vm = await _db.Events.AsNoTracking()
            .Where(e => e.Id == id && e.Status == EventStatus.Published)
            .Select(e => new EventDetailViewModel
            {
                Id = e.Id,
                Title = e.Title,
                Description = e.Description,
                BannerUrl = e.BannerUrl,
                Location = e.Location,
                StartTime = e.StartTime,
                EndTime = e.EndTime,
                CategoryName = e.Category.Name,
                OrganizerId = e.OrganizerId,
                OrganizerName = e.Organizer.FullName,
                TicketTypes = e.TicketTypes.OrderBy(t => t.Id).Select(t => new TicketTypeOptionViewModel
                {
                    Id = t.Id,
                    Name = t.Name,
                    Price = t.Price,
                    Available = t.AvailableQuantity,
                    SaleStartTime = t.SaleStartTime,
                    SaleEndTime = t.SaleEndTime
                }).ToList()
            })
            .FirstOrDefaultAsync();

        if (vm == null) return NotFound();

        var uid = User.GetUserId();
        var max = _opt.MaxTicketsPerBuyer;
        vm.MaxPerType = max;
        vm.IsOwner = uid == vm.OrganizerId;   // chỉ để hiện nút "Quản lý sự kiện", KHÔNG chặn mua

        var bought = new Dictionary<int, int>();
        if (uid != null && User.IsInRole("Client"))
        {
            bought = await _orders.GetPurchasedByTypeAsync(uid.Value, id);
            vm.PendingOrderId = await _orders.GetPendingOrderIdAsync(uid.Value);
            // Session chỉ là gợi ý: đồng bộ theo database
            if (vm.PendingOrderId == null) HttpContext.Session.Remove("PendingOrderId");
            else HttpContext.Session.SetInt32("PendingOrderId", vm.PendingOrderId.Value);
        }
        foreach (var t in vm.TicketTypes)
            t.BuyerRemaining = Math.Max(0, max - bought.GetValueOrDefault(t.Id));

        vm.LikeCount = await _db.EventLikes.CountAsync(l => l.EventId == id);
        vm.IsLiked = uid != null && await _db.EventLikes.AnyAsync(l => l.EventId == id && l.UserId == uid.Value);
        return View(vm);
    }
}
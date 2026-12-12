using Checkout.Data;
using Checkout.Models.Enums;
using Checkout.Models.ViewModels.Community;
using Checkout.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Checkout.ViewComponents;

// Dùng trong Views/Events/Details.cshtml:  @await Component.InvokeAsync("CommunityPanel", new { eventId = Model.Id })
public class CommunityPanelViewComponent : ViewComponent
{
    private const int CommentPageSize = 10;
    private readonly ApplicationDbContext _db;
    public CommunityPanelViewComponent(ApplicationDbContext db) => _db = db;

    public async Task<IViewComponentResult> InvokeAsync(int eventId)
    {
        var now = DateTime.Now;
        var ev = await _db.Events.AsNoTracking()
            .Where(e => e.Id == eventId && e.Status == EventStatus.Published)
            .Select(e => new { e.Id, e.OrganizerId, OrganizerName = e.Organizer.FullName, e.StartTime })
            .FirstOrDefaultAsync();
        if (ev == null) return Content(string.Empty);

        var uid = UserClaimsPrincipal.GetUserId();
        var vm = new CommunityPanelViewModel
        {
            EventId = ev.Id,
            OrganizerId = ev.OrganizerId,
            OrganizerName = ev.OrganizerName,
            CurrentUserId = uid,
            IsAuthenticated = uid.HasValue,
            IsClient = UserClaimsPrincipal.IsInRole("Client"),
            IsOrganizer = uid == ev.OrganizerId
        };

        vm.FollowerCount = await _db.OrganizerFollows.CountAsync(f => f.OrganizerId == ev.OrganizerId);
        if (uid.HasValue)
            vm.IsFollowing = await _db.OrganizerFollows
                .AnyAsync(f => f.FollowerId == uid.Value && f.OrganizerId == ev.OrganizerId);

        var comments = _db.EventComments.AsNoTracking().Where(c => c.EventId == eventId && !c.IsHidden);
        vm.CommentTotal = await comments.CountAsync();
        vm.Comments = await comments
            .OrderByDescending(c => c.CreatedAt).ThenByDescending(c => c.Id)
            .Take(CommentPageSize)
            .Select(c => new CommentItem
            {
                Id = c.Id,
                UserId = c.UserId,
                UserName = c.User.FullName,
                Content = c.Content,
                CreatedAt = c.CreatedAt
            })
            .ToListAsync();

        // Loại vé đã hết nhưng sự kiện chưa diễn ra: cho đăng ký chờ
        if (ev.StartTime > now)
        {
            var soldOut = await _db.TicketTypes.AsNoTracking()
                .Where(t => t.EventId == eventId && t.AvailableQuantity <= 0 && t.SaleEndTime > now)
                .OrderBy(t => t.Id)
                .Select(t => new WaitOption { TicketTypeId = t.Id, Name = t.Name })
                .ToListAsync();

            if (soldOut.Count > 0 && uid.HasValue)
            {
                var typeIds = soldOut.Select(s => s.TicketTypeId).ToList();
                var registered = await _db.WaitingLists.AsNoTracking()
                    .Where(w => w.UserId == uid.Value && !w.IsNotified && typeIds.Contains(w.TicketTypeId))
                    .Select(w => w.TicketTypeId)
                    .ToListAsync();
                foreach (var s in soldOut) s.Registered = registered.Contains(s.TicketTypeId);
            }
            vm.SoldOut = soldOut;
        }

        return View(vm);
    }
}
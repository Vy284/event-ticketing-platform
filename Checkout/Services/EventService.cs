using Checkout.Data;
using Checkout.Models.Common;
using Checkout.Models.Entities;
using Checkout.Models.Enums;
using Checkout.Models.ViewModels.Events;
using Microsoft.EntityFrameworkCore;

namespace Checkout.Services;

public interface IEventService
{
    Task<PagedResult<EventCardViewModel>> SearchAsync(EventFilterViewModel filter, int? userId = null, int pageSize = 9);
    Task<List<EventCardViewModel>> GetUpcomingAsync(int take, int? userId = null);
    Task<List<CategoryOptionViewModel>> GetCategoriesAsync();
    Task<PagedResult<EventCardViewModel>> GetLikedAsync(int userId, int page, int pageSize = 9);
}

public class EventService : IEventService
{
    private readonly ApplicationDbContext _db;
    public EventService(ApplicationDbContext db) => _db = db;

    private IQueryable<Event> OpenEvents()
    {
        var now = DateTime.UtcNow; // teamspec: lưu/so sánh UTC
        return _db.Events.AsNoTracking()
            .Where(e => e.Status == EventStatus.Published
                     && e.EndTime > now);
        // TODO (khi M1 có OrganizerProfiles):
        // && e.Organizer.OrganizerProfile.Status == OrganizerStatus.Approved
    }

    private IQueryable<EventCardViewModel> ToCards(IQueryable<Event> q, int? userId)
    {
        var uid = userId ?? -1;
        return q.Select(e => new EventCardViewModel
        {
            Id = e.Id,
            Title = e.Title,
            BannerUrl = e.BannerUrl,
            StartTime = e.StartTime,
            Location = e.Location,
            CategoryName = e.Category.Name,
            MinPrice = e.TicketTypes.Min(t => (decimal?)t.Price),
            SoldOut = e.TicketTypes.All(t => t.AvailableQuantity == 0),
            IsLiked = _db.EventLikes.Any(l => l.EventId == e.Id && l.UserId == uid)
        });
    }

    public async Task<PagedResult<EventCardViewModel>> SearchAsync(EventFilterViewModel f, int? userId = null, int pageSize = 9)
    {
        var q = OpenEvents();

        if (!string.IsNullOrWhiteSpace(f.Keyword))
        {
            var kw = f.Keyword.Trim();
            q = q.Where(e => e.Title.Contains(kw) || e.Description.Contains(kw));
        }
        if (f.CategoryId.HasValue)
        {
            var cid = f.CategoryId.Value;
            q = q.Where(e => e.CategoryId == cid);
        }
        if (f.Date.HasValue)
        {
            var dayStart = f.Date.Value.Date;
            var dayEnd = dayStart.AddDays(1);
            q = q.Where(e => e.StartTime >= dayStart && e.StartTime < dayEnd);
        }
        if (!string.IsNullOrWhiteSpace(f.Location))
        {
            var loc = f.Location.Trim();
            q = q.Where(e => e.Location.Contains(loc));
        }

        return await ToCards(q.OrderBy(e => e.StartTime).ThenBy(e => e.Id), userId)
            .ToPagedResultAsync(f.Page, pageSize);
    }

    public Task<List<EventCardViewModel>> GetUpcomingAsync(int take, int? userId = null) =>
        ToCards(OpenEvents().OrderBy(e => e.StartTime).ThenBy(e => e.Id).Take(take), userId).ToListAsync();

    public Task<List<CategoryOptionViewModel>> GetCategoriesAsync() =>
        _db.Categories.AsNoTracking().OrderBy(c => c.Name)
            .Select(c => new CategoryOptionViewModel { Id = c.Id, Name = c.Name }).ToListAsync();

    public async Task<PagedResult<EventCardViewModel>> GetLikedAsync(int userId, int page, int pageSize = 9)
    {
        var q = _db.EventLikes.AsNoTracking()
            .Where(l => l.UserId == userId && l.Event.Status == EventStatus.Published)
            .OrderByDescending(l => l.CreatedAt)
            .Select(l => l.Event);

        return await ToCards(q, userId).ToPagedResultAsync(page, pageSize);
    }
}
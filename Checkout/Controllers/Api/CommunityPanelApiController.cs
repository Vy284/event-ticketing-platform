using System.ComponentModel.DataAnnotations;
using Checkout.Data;
using Checkout.Models.Entities;
using Checkout.Models.Enums;
using Checkout.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Checkout.Controllers.Api;

public class CommentRequest
{
    [Required, StringLength(500, MinimumLength = 1)]
    public string Content { get; set; } = string.Empty;
}

// Phần còn lại của khối cộng đồng (follow, bình luận, gợi ý). Phần "like" nằm ở CommunityApiController của M2.
[ApiController]
[Route("api/community")]
public class CommunityPanelApiController : ControllerBase
{
    private const int CommentPageSize = 10;
    private readonly ApplicationDbContext _db;
    public CommunityPanelApiController(ApplicationDbContext db) => _db = db;

    // ===== Follow / bỏ follow người tổ chức =====
    [HttpPost("organizers/{id:int}/follow")]
    [Authorize(Roles = "Client")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleFollow(int id)
    {
        var uid = User.GetUserId()!.Value;
        if (uid == id) return BadRequest(new { message = "Bạn không thể tự theo dõi chính mình." });

        var ok = await _db.Users.AnyAsync(u => u.Id == id && u.Role == UserRole.Client && u.IsActive);
        if (!ok) return NotFound();

        var follow = await _db.OrganizerFollows.FindAsync(uid, id);   // khóa (FollowerId, OrganizerId)
        if (follow == null) _db.OrganizerFollows.Add(new OrganizerFollow { FollowerId = uid, OrganizerId = id });
        else _db.OrganizerFollows.Remove(follow);

        try { await _db.SaveChangesAsync(); }
        catch (DbUpdateException) { _db.ChangeTracker.Clear(); }   // bấm đúp: bỏ qua trùng khóa

        var following = await _db.OrganizerFollows.AnyAsync(f => f.FollowerId == uid && f.OrganizerId == id);
        var count = await _db.OrganizerFollows.CountAsync(f => f.OrganizerId == id);
        return Ok(new { following, count });
    }

    // ===== Xem bình luận (ai cũng xem được), mỗi trang 10 =====
    [HttpGet("events/{id:int}/comments")]
    public async Task<IActionResult> GetComments(int id, int page = 1, int? skip = null)
    {
        if (page < 1) page = 1;
        // skip = số bình luận trang đang hiển thị, để bấm "Xem thêm" không bị sót hay lặp sau khi thêm/xóa
        var offset = skip is >= 0 ? skip.Value : (page - 1) * CommentPageSize;
        var exists = await _db.Events.AnyAsync(e => e.Id == id && e.Status == EventStatus.Published);
        if (!exists) return NotFound();

        var uid = User.GetUserId();
        var query = _db.EventComments.AsNoTracking().Where(c => c.EventId == id && !c.IsHidden);
        var total = await query.CountAsync();

        var rows = await query
            .OrderByDescending(c => c.CreatedAt).ThenByDescending(c => c.Id)
            .Skip(offset).Take(CommentPageSize)
            .Select(c => new { c.Id, c.UserId, UserName = c.User.FullName, c.Content, c.CreatedAt })
            .ToListAsync();

        return Ok(new
        {
            total,
            hasMore = offset + rows.Count < total,
            items = rows.Select(c => new
            {
                id = c.Id,
                userName = c.UserName,
                content = c.Content,
                createdAt = c.CreatedAt.ToString("dd/MM/yyyy HH:mm"),
                mine = uid == c.UserId
            })
        });
    }

    // ===== Thêm bình luận (Client) =====
    [HttpPost("events/{id:int}/comments")]
    [Authorize(Roles = "Client")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AddComment(int id, [FromBody] CommentRequest req)
    {
        var content = req.Content.Trim();
        if (content.Length == 0) return BadRequest(new { message = "Nội dung bình luận không được để trống." });

        var exists = await _db.Events.AnyAsync(e => e.Id == id && e.Status == EventStatus.Published);
        if (!exists) return NotFound();

        var uid = User.GetUserId()!.Value;
        var comment = new EventComment { EventId = id, UserId = uid, Content = content };
        _db.EventComments.Add(comment);
        await _db.SaveChangesAsync();

        var name = await _db.Users.Where(u => u.Id == uid).Select(u => u.FullName).FirstAsync();
        var total = await _db.EventComments.CountAsync(c => c.EventId == id && !c.IsHidden);

        return Ok(new
        {
            total,
            item = new
            {
                id = comment.Id,
                userName = name,
                content = comment.Content,
                createdAt = comment.CreatedAt.ToString("dd/MM/yyyy HH:mm"),
                mine = true
            }
        });
    }

    // ===== Sửa bình luận của chính mình =====
    [HttpPut("events/{id:int}/comments/{commentId:int}")]
    [Authorize(Roles = "Client")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EditComment(int id, int commentId, [FromBody] CommentRequest req)
    {
        var content = req.Content.Trim();
        if (content.Length == 0) return BadRequest(new { message = "Nội dung bình luận không được để trống." });

        var uid = User.GetUserId()!.Value;
        var comment = await _db.EventComments
            .FirstOrDefaultAsync(c => c.Id == commentId && c.EventId == id && !c.IsHidden);
        if (comment == null) return NotFound();
        if (comment.UserId != uid) return StatusCode(403, new { message = "Bạn chỉ sửa được bình luận của mình." });

        comment.Content = content;
        await _db.SaveChangesAsync();

        var name = await _db.Users.Where(u => u.Id == uid).Select(u => u.FullName).FirstAsync();
        return Ok(new
        {
            item = new
            {
                id = comment.Id,
                userName = name,
                content = comment.Content,
                createdAt = comment.CreatedAt.ToString("dd/MM/yyyy HH:mm"),
                mine = true
            }
        });
    }

    // ===== Xóa bình luận của chính mình =====
    [HttpDelete("events/{id:int}/comments/{commentId:int}")]
    [Authorize(Roles = "Client")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteComment(int id, int commentId)
    {
        var uid = User.GetUserId()!.Value;
        var owner = await _db.EventComments.AsNoTracking()
            .Where(c => c.Id == commentId && c.EventId == id)
            .Select(c => (int?)c.UserId)
            .FirstOrDefaultAsync();
        if (owner == null) return NotFound();
        if (owner != uid) return StatusCode(403, new { message = "Bạn chỉ xóa được bình luận của mình." });

        await _db.EventComments.Where(c => c.Id == commentId).ExecuteDeleteAsync();
        var total = await _db.EventComments.CountAsync(c => c.EventId == id && !c.IsHidden);
        return Ok(new { total });
    }

    // ===== Gợi ý sự kiện (ai cũng gọi được) =====
    // Có eventId: cùng danh mục với sự kiện đó. Không có: theo danh mục người dùng đã mua hoặc thích.
    // Thiếu thì bù bằng các sự kiện sắp diễn ra khác.
    [HttpGet("recommendations")]
    public async Task<IActionResult> Recommendations(int? eventId)
    {
        const int take = 4;
        var now = DateTime.Now;

        IQueryable<Event> upcoming = _db.Events.AsNoTracking()
            .Where(e => e.Status == EventStatus.Published && e.StartTime > now);
        if (eventId.HasValue) upcoming = upcoming.Where(e => e.Id != eventId.Value);

        var categoryIds = new List<int>();
        if (eventId.HasValue)
        {
            var cat = await _db.Events.Where(e => e.Id == eventId.Value)
                .Select(e => (int?)e.CategoryId).FirstOrDefaultAsync();
            if (cat.HasValue) categoryIds.Add(cat.Value);
        }
        else if (User.GetUserId() is int uid)
        {
            var bought = _db.Orders.Where(o => o.BuyerId == uid && o.Status == OrderStatus.Paid)
                .Select(o => o.Event.CategoryId);
            var liked = _db.EventLikes.Where(l => l.UserId == uid).Select(l => l.Event.CategoryId);
            categoryIds = await bought.Union(liked).ToListAsync();
        }

        var picked = new List<RecRow>();
        if (categoryIds.Count > 0)
        {
            picked = await ToRows(upcoming.Where(e => categoryIds.Contains(e.CategoryId))
                .OrderBy(e => e.StartTime).Take(take));
        }
        if (picked.Count < take)
        {
            var skipIds = picked.Select(p => p.Id).ToList();
            picked.AddRange(await ToRows(upcoming.Where(e => !skipIds.Contains(e.Id))
                .OrderBy(e => e.StartTime).Take(take - picked.Count)));
        }

        return Ok(picked.Select(p => new
        {
            id = p.Id,
            title = p.Title,
            category = p.Category,
            startTime = p.StartTime.ToString("dd/MM/yyyy HH:mm"),
            price = p.MinPrice == null ? "" : p.MinPrice == 0 ? "Miễn phí" : $"Từ {p.MinPrice:N0}đ",
            url = $"/Events/Details/{p.Id}"
        }));
    }

    private static Task<List<RecRow>> ToRows(IQueryable<Event> q) =>
        q.Select(e => new RecRow
        {
            Id = e.Id,
            Title = e.Title,
            Category = e.Category.Name,
            StartTime = e.StartTime,
            MinPrice = e.TicketTypes.Min(t => (decimal?)t.Price)
        }).ToListAsync();

    private sealed class RecRow
    {
        public int Id { get; set; }
        public string Title { get; set; } = string.Empty;
        public string Category { get; set; } = string.Empty;
        public DateTime StartTime { get; set; }
        public decimal? MinPrice { get; set; }
    }
}

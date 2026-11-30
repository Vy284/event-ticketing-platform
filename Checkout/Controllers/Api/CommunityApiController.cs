using Checkout.Data;
using Checkout.Models.Entities;
using Checkout.Models.Enums;
using Checkout.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Checkout.Controllers.Api;

[ApiController]
[Route("api/community")]
public class CommunityApiController : ControllerBase
{
    private readonly ApplicationDbContext _db;
    public CommunityApiController(ApplicationDbContext db) => _db = db;

    // Bật/tắt tim. Trả về trạng thái mới và tổng số like.
    [HttpPost("events/{id:int}/like")]
    [Authorize(Roles = "Client")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleLike(int id)
    {
        var uid = User.GetUserId()!.Value;

        var exists = await _db.Events.AnyAsync(e => e.Id == id && e.Status == EventStatus.Published);
        if (!exists) return NotFound();

        var like = await _db.EventLikes.FindAsync(uid, id);   // khóa (UserId, EventId)
        if (like == null) _db.EventLikes.Add(new EventLike { UserId = uid, EventId = id });
        else _db.EventLikes.Remove(like);

        try { await _db.SaveChangesAsync(); }
        catch (DbUpdateException) { _db.ChangeTracker.Clear(); }   // bấm đúp: bỏ qua trùng khóa

        var liked = await _db.EventLikes.AnyAsync(l => l.UserId == uid && l.EventId == id);
        var count = await _db.EventLikes.CountAsync(l => l.EventId == id);
        return Ok(new { liked, count });
    }
}
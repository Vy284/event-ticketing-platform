using System.ComponentModel.DataAnnotations;
using Checkout.Data;
using Checkout.Models.Entities;
using Checkout.Models.Enums;
using Checkout.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Checkout.Controllers.Api;

public class WaitingListRequest
{
    [Range(1, int.MaxValue)]
    public int TicketTypeId { get; set; }
}

[ApiController]
[Route("api/waitinglist")]
[Authorize(Roles = "Client")]
public class WaitingListApiController : ControllerBase
{
    private readonly ApplicationDbContext _db;
    public WaitingListApiController(ApplicationDbContext db) => _db = db;

    // Đăng ký chờ vé: chỉ khi loại vé đã hết
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Join([FromBody] WaitingListRequest req)
    {
        var uid = User.GetUserId()!.Value;
        var now = DateTime.Now;

        var tt = await _db.TicketTypes.AsNoTracking()
            .Where(t => t.Id == req.TicketTypeId)
            .Select(t => new
            {
                t.Id,
                t.EventId,
                t.AvailableQuantity,
                t.SaleEndTime,
                EvStatus = t.Event.Status,
                EvStart = t.Event.StartTime,
                t.Event.OrganizerId
            })
            .FirstOrDefaultAsync();

        if (tt == null || tt.EvStatus != EventStatus.Published || tt.EvStart <= now || tt.SaleEndTime <= now)
            return NotFound(new { message = "Loại vé này không còn nhận đăng ký chờ." });
        if (tt.OrganizerId == uid)
            return BadRequest(new { message = "Bạn không thể chờ vé của sự kiện do chính mình tổ chức." });
        if (tt.AvailableQuantity > 0)
            return BadRequest(new { message = "Loại vé này vẫn còn, hãy đặt vé ngay." });

        var entry = await _db.WaitingLists.FirstOrDefaultAsync(w => w.TicketTypeId == tt.Id && w.UserId == uid);
        if (entry == null)
        {
            _db.WaitingLists.Add(new WaitingList { EventId = tt.EventId, TicketTypeId = tt.Id, UserId = uid });
        }
        else if (entry.IsNotified)
        {
            // Đã được báo mà chưa mua: xếp lại cuối hàng
            entry.IsNotified = false;
            entry.CreatedAt = now;
        }

        try { await _db.SaveChangesAsync(); }
        catch (DbUpdateException) { _db.ChangeTracker.Clear(); }   // bấm đúp: bỏ qua trùng khóa

        return Ok(new { registered = true });
    }

    // Hủy đăng ký chờ
    [HttpDelete("{ticketTypeId:int}"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Leave(int ticketTypeId)
    {
        var uid = User.GetUserId()!.Value;
        await _db.WaitingLists
            .Where(w => w.TicketTypeId == ticketTypeId && w.UserId == uid)
            .ExecuteDeleteAsync();
        return Ok(new { registered = false });
    }
}

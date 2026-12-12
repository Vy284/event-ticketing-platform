using System.Security.Claims;
using Checkout.Data;
using Checkout.Models.Enums;
using Checkout.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Checkout.Controllers.Api;

[ApiController]
[Route("api/tickets")]
public class TicketsApiController : ControllerBase
{
    private readonly ApplicationDbContext _db;
    private readonly IOrderService _orders;
    private readonly IQrService _qr;

    public TicketsApiController(ApplicationDbContext db, IOrderService orders, IQrService qr)
    {
        _db = db;
        _orders = orders;
        _qr = qr;
    }

    // Số vé còn lại theo từng loại vé của sự kiện đang mở bán
    [HttpGet("availability/{eventId:int}")]
    public async Task<IActionResult> Availability(int eventId)
    {
        var data = await _db.TicketTypes.AsNoTracking()
            .Where(t => t.EventId == eventId && t.Event.Status == EventStatus.Published)
            .OrderBy(t => t.Id)
            .Select(t => new { t.Id, t.Name, available = t.AvailableQuantity })
            .ToListAsync();
        return Ok(data);
    }

    // Ảnh QR (chỉ chủ vé xem được)
    [Authorize(Roles = "Client")]
    [HttpGet("{ticketCode}/qr")]
    public async Task<IActionResult> Qr(string ticketCode)
    {
        if (string.IsNullOrWhiteSpace(ticketCode)) return NotFound();
        var code = ticketCode.Trim();
        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        if (!await _orders.OwnsTicketAsync(code, userId)) return Forbid();
        return File(_qr.GeneratePng(code), "image/png");
    }
}
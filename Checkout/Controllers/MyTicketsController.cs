using System.Security.Claims;
using Checkout.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Checkout.Controllers;

[Authorize(Roles = "Client")]
public class MyTicketsController : Controller
{
    private readonly IOrderService _orders;
    private readonly IQrService _qr;

    public MyTicketsController(IOrderService orders, IQrService qr)
    {
        _orders = orders;
        _qr = qr;
    }

    private int UserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    public async Task<IActionResult> Orders(int page = 1) =>
        View(await _orders.GetMyOrdersAsync(UserId, page));

    public async Task<IActionResult> Details(int id)
    {
        var vm = await _orders.GetOrderDetailAsync(id, UserId);
        return vm == null ? NotFound() : View(vm);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(int id)
    {
        var (ok, error) = await _orders.CancelOrderAsync(id, UserId);
        TempData[ok ? "Success" : "Error"] = ok ? "Đã hủy đơn. Vé được trả về kho." : error;
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Resend(int id)
    {
        if (!await _orders.OwnsOrderAsync(id, UserId)) return NotFound();   // kiểm tra quyền ở server
        var (ok, error) = await _orders.ResendTicketsAsync(id);
        TempData[ok ? "Success" : "Error"] = ok ? "Đã gửi lại email vé." : error;
        return RedirectToAction(nameof(Details), new { id });
    }

    public async Task<IActionResult> Download(string ticketCode)
    {
        if (string.IsNullOrWhiteSpace(ticketCode)) return NotFound();
        var code = ticketCode.Trim();
        if (!await _orders.OwnsTicketAsync(code, UserId)) return Forbid();

        var prefix = code[..Math.Min(8, code.Length)];
        return File(_qr.GeneratePng(code), "image/png", $"ve-{prefix}.png");
    }
}
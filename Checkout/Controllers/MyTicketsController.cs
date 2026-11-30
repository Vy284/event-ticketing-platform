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
        _orders = orders; _qr = qr;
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

    // Tải ảnh QR thô của một vé (bản đẹp có thông tin vé tải bằng nút trên trang)
    public async Task<IActionResult> Download(string ticketCode)
    {
        if (!await _orders.OwnsTicketAsync(ticketCode, UserId)) return Forbid();
        return File(_qr.GeneratePng(ticketCode), "image/png", $"ve-{ticketCode[..8]}.png");
    }
}
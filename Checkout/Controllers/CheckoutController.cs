using System.Security.Claims;
using Checkout.Data;
using Checkout.Models.Enums;
using Checkout.Models.ViewModels.Checkout;
using Checkout.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Checkout.Controllers;

[Authorize(Roles = "Client")]
public class CheckoutController : Controller
{
    private const string PendingKey = "PendingOrderId";
    private const int MaxTicketsPerType = 5;
    private readonly IOrderService _orders;
    private readonly ApplicationDbContext _db;

    public CheckoutController(IOrderService orders, ApplicationDbContext db)
    {
        _orders = orders;
        _db = db;
    }

    private int UserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Reserve(ReserveRequestViewModel model)
    {
        if (!ModelState.IsValid ||
            model.Items.Count == 0 ||
            model.Items.Any(i => i.Quantity < 0 || i.Quantity > MaxTicketsPerType) ||
            model.Items.Sum(i => i.Quantity) < 1)
        {
            TempData["Error"] = $"Vui lòng chọn từ 1 đến {MaxTicketsPerType} vé cho mỗi loại vé.";
            return RedirectToAction("Details", "Events", new { id = model.EventId });
        }

        // Chủ sự kiện không được tự đặt vé sự kiện của mình (kiểm tra ở server)
        var organizerId = await _db.Events.AsNoTracking()
            .Where(e => e.Id == model.EventId)
            .Select(e => (int?)e.OrganizerId)
            .FirstOrDefaultAsync();

        if (organizerId == null) return NotFound();

        if (organizerId == UserId)
        {
            TempData["Error"] = "Bạn là người tổ chức sự kiện này nên không thể đặt vé.";
            return RedirectToAction("Details", "Events", new { id = model.EventId });
        }

        // Gộp trường hợp form bị sửa trùng TicketTypeId và bỏ các dòng 0 vé
        var quantities = model.Items
            .Where(i => i.Quantity > 0)
            .GroupBy(i => i.TicketTypeId)
            .ToDictionary(g => g.Key, g => g.Sum(x => x.Quantity));

        var result = await _orders.ReserveAsync(UserId, model.EventId, quantities);

        if (!result.Success)
        {
            TempData["Error"] = result.Error;
            return RedirectToAction("Details", "Events", new { id = model.EventId });
        }
        if (result.IsExisting)
        {
            TempData["Info"] = "Bạn đang có một đơn chờ thanh toán. Hãy hoàn tất hoặc hủy đơn này trước.";
            HttpContext.Session.SetInt32(PendingKey, result.OrderId!.Value);
            return RedirectToAction(nameof(Payment), new { id = result.OrderId });
        }
        if (result.IsFree)
            return RedirectToAction(nameof(Confirmation), new { id = result.OrderId });

        HttpContext.Session.SetInt32(PendingKey, result.OrderId!.Value);
        return RedirectToAction(nameof(Payment), new { id = result.OrderId });
    }

    [HttpGet]
    public async Task<IActionResult> Payment(int id)
    {
        var vm = await _orders.GetOrderDetailAsync(id, UserId);
        if (vm == null) return NotFound();
        if (vm.Status == OrderStatus.Paid) return RedirectToAction(nameof(Confirmation), new { id });
        if (vm.Status != OrderStatus.PendingPayment) return RedirectToAction(nameof(Failed), new { id });
        return View(vm);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> PaymentResult(int id, bool success)
    {
        var outcome = await _orders.PayAsync(id, UserId, success);
        HttpContext.Session.Remove(PendingKey);

        return outcome switch
        {
            PayOutcome.Paid => RedirectToAction(nameof(Confirmation), new { id }),
            PayOutcome.NotFound => NotFound(),
            _ => RedirectToAction(nameof(Failed), new { id })
        };
    }

    [HttpGet]
    public async Task<IActionResult> Confirmation(int id)
    {
        var vm = await _orders.GetOrderDetailAsync(id, UserId);
        if (vm == null) return NotFound();
        if (vm.Status != OrderStatus.Paid) return RedirectToAction(nameof(Failed), new { id });
        return View(vm);
    }

    [HttpGet]
    public async Task<IActionResult> Failed(int id)
    {
        var vm = await _orders.GetOrderDetailAsync(id, UserId);
        if (vm == null) return NotFound();
        if (vm.Status == OrderStatus.Paid) return RedirectToAction(nameof(Confirmation), new { id });
        return View(vm);
    }
}
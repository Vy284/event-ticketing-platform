using System.Security.Claims;
using Checkout.Models.Enums;
using Checkout.Models.ViewModels.Checkout;
using Checkout.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Checkout.Controllers;

[Authorize(Roles = "Client")]
public class CheckoutController : Controller
{
    private const string PendingKey = "PendingOrderId";
    private readonly IOrderService _orders;

    public CheckoutController(IOrderService orders) => _orders = orders;

    private int UserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Reserve(ReserveRequestViewModel model)
    {
        if (!ModelState.IsValid || model.Items.Sum(i => i.Quantity) < 1)
        {
            TempData["Error"] = "Vui lòng chọn ít nhất 1 vé (tối đa 5 vé mỗi loại).";
            return RedirectToAction("Details", "Events", new { id = model.EventId });
        }

        // Gộp trường hợp form bị sửa trùng TicketTypeId
        var quantities = model.Items.GroupBy(i => i.TicketTypeId)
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
        return View(vm);
    }
}
using System.Security.Claims;
using Checkout.Models.Enums;
using Checkout.Models.ViewModels.Checkout;
using Checkout.Services;
using Checkout.Services.Payment;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace Checkout.Controllers;

[Authorize(Roles = "Client")]
public class CheckoutController : Controller
{
    private const string PendingKey = "PendingOrderId";   // Session chỉ là gợi ý, database mới là nguồn đúng
    private readonly IOrderService _orders;
    private readonly IPaymentService _payments;
    private readonly IEnumerable<IPaymentGateway> _gateways;
    private readonly VnPayGateway _vnpay;
    private readonly BookingOptions _opt;

    public CheckoutController(IOrderService orders, IPaymentService payments,
        IEnumerable<IPaymentGateway> gateways, VnPayGateway vnpay, IOptions<BookingOptions> opt)
    {
        _orders = orders; _payments = payments; _gateways = gateways; _vnpay = vnpay; _opt = opt.Value;
    }

    private int UserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    // TODO(M1): thêm [EnableRateLimiting("reserve")] khi M1 đăng ký policy rate limiting
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Reserve(ReserveRequestViewModel model)
    {
        var max = _opt.MaxTicketsPerBuyer;
        if (!ModelState.IsValid || model.Items.Count == 0 ||
            model.Items.Any(i => i.Quantity < 0 || i.Quantity > max) ||
            model.Items.Sum(i => i.Quantity) < 1)
        {
            TempData["Error"] = $"Vui lòng chọn từ 1 đến {max} vé cho mỗi loại vé.";
            return RedirectToAction("Details", "Events", new { id = model.EventId });
        }

        // Cho phép chủ sự kiện mua vé sự kiện của mình (spec mục 1.3, để dễ demo)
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
        var order = await _orders.GetOrderDetailAsync(id, UserId);
        if (order == null) return NotFound();
        if (order.Status == OrderStatus.Paid) return RedirectToAction(nameof(Confirmation), new { id });
        if (order.Status != OrderStatus.PendingPayment) return RedirectToAction(nameof(Failed), new { id });

        return View(new PaymentViewModel
        {
            Order = order,
            FakeEnabled = _gateways.Any(g => g.Provider == "Fake" && g.IsEnabled),
            VnPayEnabled = _gateways.Any(g => g.Provider == "VNPay" && g.IsEnabled)
        });
    }

    // Người mua chọn cổng -> tạo dòng PaymentTransactions(Pending) -> chuyển sang cổng
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Pay(int id, string provider)
    {
        var gw = _gateways.FirstOrDefault(g =>
            g.Provider.Equals(provider, StringComparison.OrdinalIgnoreCase) && g.IsEnabled);
        if (gw == null)
        {
            TempData["Error"] = "Cổng thanh toán này hiện không khả dụng.";
            return RedirectToAction(nameof(Payment), new { id });
        }

        var start = await _payments.StartPaymentAsync(id, UserId, gw.Provider);
        if (!start.Ok)
        {
            TempData["Error"] = start.Error;
            return RedirectToAction(nameof(Payment), new { id });
        }

        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        if (string.IsNullOrEmpty(ip) || ip == "::1") ip = "127.0.0.1";
        var returnUrl = Url.Action(nameof(VnPayReturn), "Checkout", null, Request.Scheme)!;

        var url = gw.BuildPaymentUrl(new PaymentRequest(id, start.TxnRef!, start.Amount,
            $"Thanh toan don {id}", ip, returnUrl, _opt.ReservationMinutes));
        return Redirect(url);
    }

    // ----- Trang giả lập: chỉ chủ đơn bấm được, gọi CÙNG service xác nhận với IPN -----
    [HttpGet]
    public async Task<IActionResult> FakeGateway(string txnRef)
    {
        if (!_opt.EnableFakeGateway) return NotFound();
        var info = await _payments.GetTxnForBuyerAsync("Fake", txnRef, UserId);
        if (info == null) return NotFound();
        if (info.Status != PaymentStatus.Pending) return RedirectToAction(nameof(Result), new { id = info.OrderId });

        return View(new FakeGatewayViewModel
        {
            TxnRef = info.TxnRef,
            OrderId = info.OrderId,
            OrderCode = info.OrderCode,
            EventTitle = info.EventTitle,
            Amount = info.Amount
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> FakeGatewayResult(string txnRef, bool success)
    {
        if (!_opt.EnableFakeGateway) return NotFound();
        var info = await _payments.GetTxnForBuyerAsync("Fake", txnRef, UserId);
        if (info == null) return NotFound();

        await _payments.ConfirmPaymentAsync("Fake", txnRef, info.Amount, success, "fake-gateway");
        return RedirectToAction(nameof(Result), new { id = info.OrderId });
    }

    // ----- Trang return của VNPay: CHỈ để hiển thị. Việc xác nhận đơn do IPN làm -----
    [HttpGet]
    public async Task<IActionResult> VnPayReturn()
    {
        var q = Request.Query.ToDictionary(k => k.Key, v => v.Value.ToString());
        if (!_vnpay.ValidateSignature(q) || !q.TryGetValue("vnp_TxnRef", out var txnRef))
        {
            TempData["Error"] = "Dữ liệu trả về từ VNPay không hợp lệ.";
            return RedirectToAction("Orders", "MyTickets");
        }
        var info = await _payments.GetTxnForBuyerAsync("VNPay", txnRef, UserId);
        if (info == null) return NotFound();
        return RedirectToAction(nameof(Result), new { id = info.OrderId });
    }

    [HttpGet]
    public async Task<IActionResult> Result(int id)
    {
        var vm = await _orders.GetOrderDetailAsync(id, UserId);
        if (vm == null) return NotFound();

        if (vm.Status == OrderStatus.PendingPayment)
            return View("Processing", vm);          // đang chờ IPN, trang tự refresh

        HttpContext.Session.Remove(PendingKey);
        return vm.Status == OrderStatus.Paid
            ? RedirectToAction(nameof(Confirmation), new { id })
            : RedirectToAction(nameof(Failed), new { id });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CancelPending(int id)
    {
        var (ok, error) = await _orders.CancelPendingOrderAsync(id, UserId);
        HttpContext.Session.Remove(PendingKey);
        TempData[ok ? "Success" : "Error"] = ok ? "Đã hủy đơn chờ thanh toán. Vé đã được trả về kho." : error;
        return RedirectToAction("Index", "Events");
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
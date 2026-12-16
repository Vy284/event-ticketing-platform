using System.Text.Json;
using Checkout.Services;
using Checkout.Services.Payment;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Checkout.Controllers.Api;

[ApiController]
[Route("api/payment")]
[AllowAnonymous]
public class PaymentApiController : ControllerBase
{
    private readonly IPaymentService _payments;
    private readonly VnPayGateway _vnpay;
    private readonly ILogger<PaymentApiController> _log;

    public PaymentApiController(IPaymentService payments, VnPayGateway vnpay, ILogger<PaymentApiController> log)
    {
        _payments = payments; _vnpay = vnpay; _log = log;
    }

    // VNPay gọi GET (không có cookie, không có antiforgery); bảo vệ bằng chữ ký + số tiền
    [HttpGet("vnpay-ipn")]
    public async Task<IActionResult> VnPayIpn()
    {
        var q = Request.Query.ToDictionary(k => k.Key, v => v.Value.ToString());

        if (!_vnpay.ValidateSignature(q)) return Rsp("97", "Invalid signature");
        if (!q.TryGetValue("vnp_TxnRef", out var txnRef) ||
            !long.TryParse(q.GetValueOrDefault("vnp_Amount"), out var amount100))
            return Rsp("99", "Invalid request");

        var success = q.GetValueOrDefault("vnp_ResponseCode") == "00"
                      && q.GetValueOrDefault("vnp_TransactionStatus") == "00";
        try
        {
            var r = await _payments.ConfirmPaymentAsync("VNPay", txnRef, amount100 / 100m, success,
                                                        Request.QueryString.Value);
            return r switch
            {
                PayConfirmResult.NotFound => Rsp("01", "Order not found"),
                PayConfirmResult.AmountMismatch => Rsp("04", "Invalid amount"),
                _ => Rsp("00", "Confirm Success")      // kể cả lặp / NeedsRefund: để VNPay ngừng gọi lại
            };
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "IPN VNPay lỗi, TxnRef {TxnRef}", txnRef);
            return Rsp("99", "Unknown error");          // VNPay sẽ gọi lại
        }
    }

    // VNPay đòi đúng tên "RspCode"/"Message" (không camelCase)
    private ContentResult Rsp(string code, string msg) =>
        Content(JsonSerializer.Serialize(new { RspCode = code, Message = msg }), "application/json");
}
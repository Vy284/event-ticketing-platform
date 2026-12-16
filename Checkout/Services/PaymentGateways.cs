using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;

namespace Checkout.Services.Payment;

public record PaymentRequest(int OrderId, string TxnRef, decimal Amount, string OrderInfo,
                             string ClientIp, string ReturnUrl, int ExpireMinutes);

public interface IPaymentGateway
{
    string Provider { get; }          // "Fake" | "VNPay" (lưu vào PaymentTransactions.Provider)
    bool IsEnabled { get; }
    string BuildPaymentUrl(PaymentRequest request);
}

// ---------- Trang giả lập (Must) ----------
public class FakeGateway : IPaymentGateway
{
    private readonly BookingOptions _opt;
    public FakeGateway(IOptions<BookingOptions> opt) => _opt = opt.Value;

    public string Provider => "Fake";
    public bool IsEnabled => _opt.EnableFakeGateway;

    public string BuildPaymentUrl(PaymentRequest r) =>
        $"/Checkout/FakeGateway?txnRef={Uri.EscapeDataString(r.TxnRef)}";
}

// ---------- VNPay sandbox (Should) ----------
public class VnPayOptions
{
    public const string Section = "VNPay";
    public string TmnCode { get; set; } = "";
    public string HashSecret { get; set; } = "";   // để trong user-secrets / biến môi trường
    public string BaseUrl { get; set; } = "https://sandbox.vnpayment.vn/paymentv2/vpcpay.html";
}

public class VnPayGateway : IPaymentGateway
{
    private readonly VnPayOptions _o;
    public VnPayGateway(IOptions<VnPayOptions> o) => _o = o.Value;

    public string Provider => "VNPay";
    public bool IsEnabled =>
        !string.IsNullOrWhiteSpace(_o.TmnCode) && !string.IsNullOrWhiteSpace(_o.HashSecret);

    public string BuildPaymentUrl(PaymentRequest r)
    {
        // VNPay yêu cầu giờ GMT+7 bất kể server đặt ở múi giờ nào
        var vn = TimeZoneInfo.FindSystemTimeZoneById("Asia/Ho_Chi_Minh");
        var now = TimeZoneInfo.ConvertTime(DateTime.UtcNow, vn);

        var p = new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["vnp_Version"] = "2.1.0",
            ["vnp_Command"] = "pay",
            ["vnp_TmnCode"] = _o.TmnCode,
            ["vnp_Amount"] = ((long)(r.Amount * 100)).ToString(),
            ["vnp_CreateDate"] = now.ToString("yyyyMMddHHmmss"),
            ["vnp_CurrCode"] = "VND",
            ["vnp_IpAddr"] = r.ClientIp,
            ["vnp_Locale"] = "vn",
            ["vnp_OrderInfo"] = r.OrderInfo,
            ["vnp_OrderType"] = "other",
            ["vnp_ReturnUrl"] = r.ReturnUrl,
            ["vnp_TxnRef"] = r.TxnRef,
            ["vnp_ExpireDate"] = now.AddMinutes(r.ExpireMinutes).ToString("yyyyMMddHHmmss")
        };
        var query = BuildQuery(p);
        return $"{_o.BaseUrl}?{query}&vnp_SecureHash={Sign(query)}";
    }

    // Dùng cho IPN và trang return. `all` là toàn bộ query string đã giải mã.
    public bool ValidateSignature(IDictionary<string, string> all)
    {
        if (!all.TryGetValue("vnp_SecureHash", out var hash) || string.IsNullOrEmpty(hash)) return false;

        var p = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var kv in all)
        {
            if (!kv.Key.StartsWith("vnp_", StringComparison.Ordinal)) continue;
            if (kv.Key is "vnp_SecureHash" or "vnp_SecureHashType") continue;
            if (string.IsNullOrEmpty(kv.Value)) continue;
            p[kv.Key] = kv.Value;
        }
        var expected = Sign(BuildQuery(p));
        return CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(expected), Encoding.ASCII.GetBytes(hash.ToLowerInvariant()));
    }

    private static string BuildQuery(SortedDictionary<string, string> p) =>
        string.Join("&", p.Where(x => !string.IsNullOrEmpty(x.Value))
            .Select(x => $"{WebUtility.UrlEncode(x.Key)}={WebUtility.UrlEncode(x.Value)}"));

    private string Sign(string data)
    {
        using var h = new HMACSHA512(Encoding.UTF8.GetBytes(_o.HashSecret));
        return Convert.ToHexString(h.ComputeHash(Encoding.UTF8.GetBytes(data))).ToLowerInvariant();
    }
}
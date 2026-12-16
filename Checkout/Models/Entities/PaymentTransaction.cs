using Checkout.Models.Enums;

namespace Checkout.Models.Entities;

public class PaymentTransaction
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public string Provider { get; set; } = string.Empty;   // "Fake" | "VNPay"
    public string TxnRef { get; set; } = string.Empty;
    public PaymentType Type { get; set; }
    public decimal Amount { get; set; }
    public PaymentStatus Status { get; set; }
    public string? RawResponse { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;

    public Order Order { get; set; } = null!;
}
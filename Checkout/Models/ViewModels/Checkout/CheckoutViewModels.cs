using System.ComponentModel.DataAnnotations;
using Checkout.Models.Enums;
using Checkout.Services;

namespace Checkout.Models.ViewModels.Checkout;

public class ReserveRequestViewModel
{
    public int EventId { get; set; }
    public List<ReserveItemViewModel> Items { get; set; } = new();
}

public class ReserveItemViewModel
{
    public int TicketTypeId { get; set; }
    [Range(0, 99)]            // giới hạn thật do BookingOptions.MaxTicketsPerBuyer kiểm tra ở server
    public int Quantity { get; set; }
}

public class OrderLineViewModel
{
    public string TicketTypeName { get; set; } = string.Empty;
    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }
}

public class TicketLineViewModel
{
    public int Id { get; set; }
    public string TicketCode { get; set; } = string.Empty;
    public string TicketTypeName { get; set; } = string.Empty;
    public TicketStatus Status { get; set; }
}

public class OrderListItemViewModel
{
    public int Id { get; set; }
    public string OrderCode { get; set; } = string.Empty;
    public string EventTitle { get; set; } = string.Empty;
    public DateTime EventStart { get; set; }
    public OrderStatus Status { get; set; }
    public decimal TotalAmount { get; set; }
    public int TicketCount { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class OrderDetailViewModel
{
    public int Id { get; set; }
    public string OrderCode { get; set; } = string.Empty;
    public int EventId { get; set; }
    public string EventTitle { get; set; } = string.Empty;
    public DateTime EventStart { get; set; }
    public DateTime? EventScheduleChangedAt { get; set; }
    public string Location { get; set; } = string.Empty;
    public OrderStatus Status { get; set; }
    public decimal TotalAmount { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? PaidAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public bool HasRefundPending { get; set; }       // có tiền đã thu nhưng đơn không xác nhận được
    public List<OrderLineViewModel> Items { get; set; } = new();
    public List<TicketLineViewModel> Tickets { get; set; } = new();

    public bool CanCancel { get; set; }
    public DateTime CancelDeadline { get; set; }

    public int RemainingSeconds =>
        (int)Math.Max(0, Math.Ceiling((ExpiresAt - AppClock.Now).TotalSeconds));
}

public class PaymentViewModel
{
    public OrderDetailViewModel Order { get; set; } = null!;
    public bool FakeEnabled { get; set; }
    public bool VnPayEnabled { get; set; }
}

public class FakeGatewayViewModel
{
    public string TxnRef { get; set; } = string.Empty;
    public int OrderId { get; set; }
    public string OrderCode { get; set; } = string.Empty;
    public string EventTitle { get; set; } = string.Empty;
    public decimal Amount { get; set; }
}
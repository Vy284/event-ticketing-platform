using Checkout.Models.Common;
using Checkout.Models.Enums;

namespace Checkout.Models.ViewModels.Reports;

public class ReportHeaderViewModel
{
    public int EventId { get; set; }
    public string Title { get; set; } = string.Empty;
    public DateTime StartTime { get; set; }
    public EventStatus Status { get; set; }
    public string ActiveTab { get; set; } = "orders";
}

public class EventOrderRowViewModel
{
    public string OrderCode { get; set; } = string.Empty;
    public string BuyerName { get; set; } = string.Empty;
    public string BuyerEmail { get; set; } = string.Empty;
    public OrderStatus Status { get; set; }
    public decimal TotalAmount { get; set; }
    public int TicketCount { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? PaidAt { get; set; }
}

public class EventOrdersPageViewModel
{
    public ReportHeaderViewModel Header { get; set; } = new();
    public OrderStatus? StatusFilter { get; set; }
    public int PaidOrders { get; set; }
    public decimal Revenue { get; set; }
    public PagedResult<EventOrderRowViewModel> Result { get; set; } = new();
}

public class AttendeeRowViewModel
{
    public string TicketCode { get; set; } = string.Empty;
    public string TicketTypeName { get; set; } = string.Empty;
    public string BuyerName { get; set; } = string.Empty;
    public string BuyerEmail { get; set; } = string.Empty;
    public TicketStatus Status { get; set; }
    public DateTime? CheckedInAt { get; set; }
}

public class EventAttendeesPageViewModel
{
    public ReportHeaderViewModel Header { get; set; } = new();
    public string? Keyword { get; set; }
    public int Total { get; set; }
    public int CheckedIn { get; set; }
    public PagedResult<AttendeeRowViewModel> Result { get; set; } = new();
}
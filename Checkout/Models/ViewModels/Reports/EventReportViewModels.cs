using Checkout.Models.Common;
using Checkout.Models.Enums;

namespace Checkout.Models.ViewModels.Reports;

public class EventReportHeaderViewModel
{
    public int EventId { get; set; }
    public string EventTitle { get; set; } = string.Empty;
    public EventStatus Status { get; set; }
    public DateTime StartTime { get; set; }
    public DateTime EndTime { get; set; }
    public string Location { get; set; } = string.Empty;
}

public class OrderItemBrief
{
    public string Name { get; set; } = string.Empty;
    public int Quantity { get; set; }
}

public class OrderReportRowViewModel
{
    public int Id { get; set; }
    public string OrderCode { get; set; } = string.Empty;
    public string BuyerName { get; set; } = string.Empty;
    public string BuyerEmail { get; set; } = string.Empty;
    public int TicketCount { get; set; }
    public decimal TotalAmount { get; set; }
    public OrderStatus Status { get; set; }
    public string? PaymentMethod { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? PaidAt { get; set; }
    public List<OrderItemBrief> ItemDetails { get; set; } = new();

    public string TicketSummary => string.Join(", ", ItemDetails.Select(x => $"{x.Quantity}x {x.Name}"));
}

public class EventOrdersReportViewModel
{
    public EventReportHeaderViewModel Event { get; set; } = new();
    public OrderStatus? StatusFilter { get; set; }
    public PagedResult<OrderReportRowViewModel> Orders { get; set; } = new();
}

public class AttendeeListItemViewModel
{
    public int TicketId { get; set; }
    public string TicketCode { get; set; } = string.Empty;
    public string TicketTypeName { get; set; } = string.Empty;
    public string BuyerName { get; set; } = string.Empty;
    public string BuyerEmail { get; set; } = string.Empty;
    public string OrderCode { get; set; } = string.Empty;
    public TicketStatus Status { get; set; }
    public DateTime? CheckedInAt { get; set; }
    public int? CheckedInBy { get; set; }
    public string? CheckedInByName { get; set; }
}

public class EventAttendeesReportViewModel
{
    public EventReportHeaderViewModel Event { get; set; } = new();
    public string? Keyword { get; set; }
    public string CheckedInFilter { get; set; } = "all"; // all | used | active
    public int TotalValidTickets { get; set; }
    public int CheckedInCount { get; set; }
    public PagedResult<AttendeeListItemViewModel> Attendees { get; set; } = new();
}

public class DailyStatDto
{
    public string DateLabel { get; set; } = string.Empty;
    public int TicketsSold { get; set; }
    public decimal Revenue { get; set; }
}

public class TicketTypeBreakdownDto
{
    public string Name { get; set; } = string.Empty;
    public decimal Price { get; set; }
    public int TotalQuantity { get; set; }
    public int SoldQuantity { get; set; }
    public int AvailableQuantity { get; set; }
    public decimal Revenue { get; set; }
}

public class EventStatsDto
{
    // KPI tổng quan
    public decimal TotalRevenue { get; set; }
    public int TotalTicketsSold { get; set; }
    public int TotalTicketsIssued { get; set; }
    public int TotalOrdersPaid { get; set; }
    public int CheckedInCount { get; set; }
    public int ValidTicketsCount { get; set; }
    public double CheckInRate { get; set; }

    // Thống kê khán giả
    public int DistinctBuyers { get; set; }
    public int NewBuyers { get; set; }
    public int ReturningBuyers { get; set; }
    public int OrganizerFollowers { get; set; }
    public int EventLikes { get; set; }

    // Dữ liệu biểu đồ
    public List<DailyStatDto> DailyStats { get; set; } = new();
    public List<TicketTypeBreakdownDto> TicketTypeBreakdown { get; set; } = new();
}

public class DashboardViewModel
{
    public EventReportHeaderViewModel Event { get; set; } = new();
    public EventStatsDto Stats { get; set; } = new();
}
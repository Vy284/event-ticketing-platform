using Checkout.Models.Enums;

namespace Checkout.Models.ViewModels.Reports;

public class OrganizerDashboardViewModel
{
    public decimal TotalRevenue { get; set; }
    public int PaidOrders { get; set; }
    public int Buyers { get; set; }
    public int ReturningBuyers { get; set; }
    public int TicketsSold { get; set; }
    public int TicketsCheckedIn { get; set; }
    public int EventCount { get; set; }
    public int Likes { get; set; }
    public int Followers { get; set; }

    public List<string> DayLabels { get; set; } = new();
    public List<decimal> DayRevenue { get; set; } = new();
    public List<int> DayTickets { get; set; } = new();
    public List<DashboardNameCount> ByType { get; set; } = new();
    public List<DashboardEventRow> PerEvent { get; set; } = new();

    public double CheckInRate => TicketsSold == 0 ? 0 : Math.Round(TicketsCheckedIn * 100.0 / TicketsSold, 1);
}

public class DashboardNameCount
{
    public string Name { get; set; } = string.Empty;
    public int Count { get; set; }
}

public class DashboardEventRow
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public EventStatus Status { get; set; }
    public DateTime Start { get; set; }
    public int Capacity { get; set; }
    public int Sold { get; set; }
    public int CheckedIn { get; set; }
    public decimal Revenue { get; set; }
}
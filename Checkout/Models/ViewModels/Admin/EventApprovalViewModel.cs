namespace Checkout.Models.ViewModels.Admin;

public class ApprovalTicketViewModel
{
    public string Name { get; set; } = string.Empty;
    public decimal Price { get; set; }
    public int TotalQuantity { get; set; }
}

public class EventApprovalViewModel
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string? BannerUrl { get; set; }
    public string Location { get; set; } = string.Empty;
    public string CategoryName { get; set; } = string.Empty;
    public string OrganizerName { get; set; } = string.Empty;
    public DateTime StartTime { get; set; }
    public DateTime EndTime { get; set; }
    public List<ApprovalTicketViewModel> Tickets { get; set; } = new();

    public string CoverStyle => string.IsNullOrEmpty(BannerUrl)
        ? $"background:linear-gradient(135deg,hsl({Id * 47 % 360},85%,58%),hsl({(Id * 47 + 70) % 360},85%,48%))"
        : $"background-image:url('{BannerUrl}')";
}
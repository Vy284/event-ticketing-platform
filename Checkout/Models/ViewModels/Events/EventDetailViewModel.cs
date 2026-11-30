namespace Checkout.Models.ViewModels.Events;

public class TicketTypeOptionViewModel
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public decimal Price { get; set; }
    public int Available { get; set; }
    public DateTime SaleStartTime { get; set; }
    public DateTime SaleEndTime { get; set; }

    public bool CanBuy => Available > 0 && DateTime.Now >= SaleStartTime && DateTime.Now <= SaleEndTime;
}

public class EventDetailViewModel
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string? BannerUrl { get; set; }
    public string Location { get; set; } = string.Empty;
    public DateTime StartTime { get; set; }
    public DateTime EndTime { get; set; }
    public string CategoryName { get; set; } = string.Empty;
    public int OrganizerId { get; set; }
    public string OrganizerName { get; set; } = string.Empty;
    public bool IsOwner { get; set; }
    public int MaxPerType { get; set; }
    public List<TicketTypeOptionViewModel> TicketTypes { get; set; } = new();
    public bool IsLiked { get; set; }
    public int LikeCount { get; set; }

    public string CoverStyle => string.IsNullOrEmpty(BannerUrl)
        ? $"background:linear-gradient(135deg,hsl({Id * 47 % 360},85%,58%),hsl({(Id * 47 + 70) % 360},85%,48%))"
        : $"background-image:url('{BannerUrl}')";
}
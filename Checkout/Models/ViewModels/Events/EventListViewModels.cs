using Checkout.Models.Common;

namespace Checkout.Models.ViewModels.Events;

public class EventFilterViewModel
{
    public string? Keyword { get; set; }
    public int? CategoryId { get; set; }
    public DateTime? Date { get; set; }
    public string? Location { get; set; }
    public int Page { get; set; } = 1;
}

public class CategoryOptionViewModel
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
}

public class EventCardViewModel
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? BannerUrl { get; set; }
    public DateTime StartTime { get; set; }
    public string Location { get; set; } = string.Empty;
    public string CategoryName { get; set; } = string.Empty;
    public decimal? MinPrice { get; set; }
    public bool SoldOut { get; set; }
    public bool IsLiked { get; set; }

    // Không có banner thì dùng gradient màu theo Id
    public string CoverStyle => string.IsNullOrEmpty(BannerUrl)
        ? $"background:linear-gradient(135deg,hsl({Id * 47 % 360},85%,58%),hsl({(Id * 47 + 70) % 360},85%,48%))"
        : $"background-image:url('{BannerUrl}')";

    public string PriceText => MinPrice == null ? "Đang cập nhật"
        : MinPrice == 0 ? "Miễn phí"
        : "Từ " + MinPrice.Value.ToString("N0") + "đ";
}

public class EventListPageViewModel
{
    public EventFilterViewModel Filter { get; set; } = new();
    public List<CategoryOptionViewModel> Categories { get; set; } = new();
    public PagedResult<EventCardViewModel> Result { get; set; } = new();
}

public class HomeViewModel
{
    public List<CategoryOptionViewModel> Categories { get; set; } = new();
    public List<EventCardViewModel> Upcoming { get; set; } = new();
}
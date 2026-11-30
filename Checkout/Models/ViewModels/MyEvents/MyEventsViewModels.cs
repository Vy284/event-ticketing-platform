using System.ComponentModel.DataAnnotations;
using Checkout.Models.Enums;
using Checkout.Models.ViewModels.Events;

namespace Checkout.Models.ViewModels.MyEvents;

public class TicketTypeFormViewModel
{
    [Required(ErrorMessage = "Vui lòng nhập tên loại vé"), StringLength(100)]
    public string Name { get; set; } = string.Empty;

    [Range(0, 100000000, ErrorMessage = "Giá vé phải từ 0 trở lên")]
    public decimal Price { get; set; }

    [Range(1, 100000, ErrorMessage = "Số lượng vé phải lớn hơn 0")]
    public int TotalQuantity { get; set; } = 100;

    [Required(ErrorMessage = "Vui lòng chọn thời gian mở bán")]
    public DateTime? SaleStartTime { get; set; }

    [Required(ErrorMessage = "Vui lòng chọn thời gian đóng bán")]
    public DateTime? SaleEndTime { get; set; }
}

public class EventFormViewModel : IValidatableObject
{
    public int? Id { get; set; }

    [Required(ErrorMessage = "Vui lòng nhập tên sự kiện"), StringLength(200)]
    [Display(Name = "Tên sự kiện")]
    public string Title { get; set; } = string.Empty;

    [Required(ErrorMessage = "Vui lòng nhập mô tả")]
    [Display(Name = "Mô tả")]
    public string Description { get; set; } = string.Empty;

    [Range(1, int.MaxValue, ErrorMessage = "Vui lòng chọn danh mục")]
    [Display(Name = "Danh mục")]
    public int CategoryId { get; set; }

    [Required(ErrorMessage = "Vui lòng nhập địa điểm"), StringLength(300)]
    [Display(Name = "Địa điểm")]
    public string Location { get; set; } = string.Empty;

    [Required(ErrorMessage = "Vui lòng chọn thời gian bắt đầu")]
    [Display(Name = "Bắt đầu")]
    public DateTime? StartTime { get; set; }

    [Required(ErrorMessage = "Vui lòng chọn thời gian kết thúc")]
    [Display(Name = "Kết thúc")]
    public DateTime? EndTime { get; set; }

    public string? BannerUrl { get; set; }
    public IFormFile? BannerFile { get; set; }

    public List<TicketTypeFormViewModel> TicketTypes { get; set; } = new();

    // Chỉ để hiển thị
    public EventStatus? Status { get; set; }
    public string? RejectionReason { get; set; }
    public List<CategoryOptionViewModel> Categories { get; set; } = new();

    public IEnumerable<ValidationResult> Validate(ValidationContext ctx)
    {
        if (StartTime.HasValue && StartTime.Value <= DateTime.Now)
            yield return new ValidationResult("Thời gian bắt đầu phải ở tương lai.", new[] { nameof(StartTime) });

        if (StartTime.HasValue && EndTime.HasValue && EndTime.Value <= StartTime.Value)
            yield return new ValidationResult("Thời gian kết thúc phải sau thời gian bắt đầu.", new[] { nameof(EndTime) });

        if (TicketTypes.Count == 0)
            yield return new ValidationResult("Cần ít nhất 1 loại vé.", new[] { nameof(TicketTypes) });

        for (var i = 0; i < TicketTypes.Count; i++)
        {
            var t = TicketTypes[i];
            var label = $"Loại vé {i + 1}";

            if (t.SaleStartTime.HasValue && t.SaleEndTime.HasValue && t.SaleEndTime.Value <= t.SaleStartTime.Value)
                yield return new ValidationResult($"{label}: thời gian đóng bán phải sau thời gian mở bán.");

            if (EndTime.HasValue && t.SaleEndTime.HasValue && t.SaleEndTime.Value > EndTime.Value)
                yield return new ValidationResult($"{label}: phải đóng bán trước khi sự kiện kết thúc.");

            // Mới: đóng bán phải ở tương lai
            if (t.SaleEndTime.HasValue && t.SaleEndTime.Value <= DateTime.Now)
                yield return new ValidationResult($"{label}: thời gian đóng bán phải ở tương lai.");

            // Mới: tên loại vé không được trùng nhau
            var name = (t.Name ?? "").Trim().ToLower();
            if (name.Length > 0 && TicketTypes.Count(x => (x.Name ?? "").Trim().ToLower() == name) > 1)
                yield return new ValidationResult($"{label}: tên loại vé bị trùng.");
        }
    }
}

public class MyEventListItemViewModel
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? BannerUrl { get; set; }
    public string Location { get; set; } = string.Empty;
    public DateTime StartTime { get; set; }
    public EventStatus Status { get; set; }
    public string? RejectionReason { get; set; }
    public int Total { get; set; }
    public int Sold { get; set; }

    public string CoverStyle => string.IsNullOrEmpty(BannerUrl)
        ? $"background:linear-gradient(135deg,hsl({Id * 47 % 360},85%,58%),hsl({(Id * 47 + 70) % 360},85%,48%))"
        : $"background-image:url('{BannerUrl}')";
}
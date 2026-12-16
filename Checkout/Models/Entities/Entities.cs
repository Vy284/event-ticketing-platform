using Checkout.Models.Enums;

namespace Checkout.Models.Entities;

public class User
{
    public int Id { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public string? AvatarUrl { get; set; }
    public string? Bio { get; set; }
    public UserRole Role { get; set; }
    public int? OwnerClientId { get; set; }          // chỉ Staff: Client chủ
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.Now;

    public User? OwnerClient { get; set; }
}

public class Category
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Slug { get; set; } = string.Empty;
    public string? Description { get; set; }
}

public class Event
{
    public int Id { get; set; }
    public int OrganizerId { get; set; }
    public int CategoryId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string? BannerUrl { get; set; }
    public string Location { get; set; } = string.Empty;
    public DateTime StartTime { get; set; }
    public DateTime EndTime { get; set; }
    public EventStatus Status { get; set; }
    public string? RejectionReason { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime? CancelledAt { get; set; }
    public DateTime? ScheduleChangedAt { get; set; }   // M3 ghi khi đổi giờ/địa điểm; M2 dùng cho quy tắc hủy vé

    public User Organizer { get; set; } = null!;
    public Category Category { get; set; } = null!;
    public List<TicketType> TicketTypes { get; set; } = new();
    public List<EventStaff> StaffAssignments { get; set; } = new();
}

public class TicketType
{
    public int Id { get; set; }
    public int EventId { get; set; }
    public string Name { get; set; } = string.Empty;
    public decimal Price { get; set; }
    public int TotalQuantity { get; set; }
    public int AvailableQuantity { get; set; }
    public DateTime SaleStartTime { get; set; }
    public DateTime SaleEndTime { get; set; }

    public Event Event { get; set; } = null!;
}

public class Order
{
    public int Id { get; set; }
    public int EventId { get; set; }
    public int BuyerId { get; set; }
    public string OrderCode { get; set; } = string.Empty;
    public decimal TotalAmount { get; set; }
    public OrderStatus Status { get; set; }
    public string? PaymentMethod { get; set; }
    public DateTime? PaidAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public DateTime? ReminderSentAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime? CancelledAt { get; set; }

    public Event Event { get; set; } = null!;
    public User Buyer { get; set; } = null!;
    public List<OrderItem> Items { get; set; } = new();
    public List<Ticket> Tickets { get; set; } = new();
}

public class OrderItem
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public int TicketTypeId { get; set; }
    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }

    public Order Order { get; set; } = null!;
    public TicketType TicketType { get; set; } = null!;
}

public class Ticket
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public int TicketTypeId { get; set; }
    public string TicketCode { get; set; } = string.Empty;
    public TicketStatus Status { get; set; }
    public DateTime? CheckedInAt { get; set; }
    public int? CheckedInBy { get; set; }

    public Order Order { get; set; } = null!;
    public TicketType TicketType { get; set; } = null!;
}

public class EventStaff
{
    public int EventId { get; set; }
    public int StaffId { get; set; }
    public DateTime AssignedAt { get; set; } = DateTime.Now;

    public Event Event { get; set; } = null!;
    public User Staff { get; set; } = null!;
}

public class EventComment
{
    public int Id { get; set; }
    public int EventId { get; set; }
    public int UserId { get; set; }
    public string Content { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public bool IsHidden { get; set; }

    public Event Event { get; set; } = null!;
    public User User { get; set; } = null!;
}

public class EventLike
{
    public int UserId { get; set; }
    public int EventId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;

    public User User { get; set; } = null!;
    public Event Event { get; set; } = null!;
}

public class OrganizerFollow
{
    public int FollowerId { get; set; }
    public int OrganizerId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;

    public User Follower { get; set; } = null!;
    public User Organizer { get; set; } = null!;
}

public class WaitingList
{
    public int Id { get; set; }
    public int EventId { get; set; }
    public int TicketTypeId { get; set; }
    public int UserId { get; set; }
    public bool IsNotified { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;

    public Event Event { get; set; } = null!;
    public TicketType TicketType { get; set; } = null!;
    public User User { get; set; } = null!;
}
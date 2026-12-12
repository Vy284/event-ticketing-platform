namespace Checkout.Models.ViewModels.Community;

public class CommunityPanelViewModel
{
    public int EventId { get; set; }
    public int OrganizerId { get; set; }
    public string OrganizerName { get; set; } = string.Empty;
    public int FollowerCount { get; set; }
    public bool IsFollowing { get; set; }

    public int? CurrentUserId { get; set; }
    public bool IsAuthenticated { get; set; }
    public bool IsClient { get; set; }
    public bool IsOrganizer { get; set; }   // người xem chính là chủ sự kiện

    public int CommentTotal { get; set; }
    public List<CommentItem> Comments { get; set; } = new();
    public List<WaitOption> SoldOut { get; set; } = new();
}

public class CommentItem
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public string UserName { get; set; } = string.Empty;
    public string Content { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
}

public class WaitOption
{
    public int TicketTypeId { get; set; }
    public string Name { get; set; } = string.Empty;
    public bool Registered { get; set; }
}

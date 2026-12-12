namespace Checkout.Models.ViewModels.MyEvents;

public class StaffRowViewModel
{
    public int Id { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public bool IsActive { get; set; }
}

public class AssignStaffViewModel
{
    public int EventId { get; set; }
    public string Title { get; set; } = string.Empty;
    public List<StaffRowViewModel> Assigned { get; set; } = new();
    public List<StaffRowViewModel> Available { get; set; } = new();
    public bool HasAnyStaff { get; set; }
}
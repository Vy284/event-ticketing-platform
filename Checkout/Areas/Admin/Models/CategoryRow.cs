namespace Checkout.Areas.Admin.Models;

public class CategoryRow
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public int EventCount { get; set; }
}

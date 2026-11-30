using Microsoft.EntityFrameworkCore;

namespace Checkout.Models.Common;

public class PagedInfo
{
    public int Page { get; set; }
    public int PageSize { get; set; }
    public int TotalItems { get; set; }
    public int TotalPages => PageSize == 0 ? 0 : (int)Math.Ceiling(TotalItems / (double)PageSize);
}

public class PagedResult<T> : PagedInfo
{
    public List<T> Items { get; set; } = new();
}

public static class PagedExtensions
{
    // Nhớ OrderBy trước khi gọi
    public static async Task<PagedResult<T>> ToPagedResultAsync<T>(this IQueryable<T> query, int page, int pageSize)
    {
        if (page < 1) page = 1;
        var total = await query.CountAsync();
        var items = await query.Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();
        return new PagedResult<T> { Items = items, Page = page, PageSize = pageSize, TotalItems = total };
    }
}
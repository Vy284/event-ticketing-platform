using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Checkout.Data;
using Checkout.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Checkout.Controllers;

[Authorize(Policy = "AdminOnly")]
public class AdminCategoriesController : Controller
{
    private readonly ApplicationDbContext _db;
    public AdminCategoriesController(ApplicationDbContext db) => _db = db;

    public async Task<IActionResult> Index()
    {
        var items = await _db.Categories.AsNoTracking()
            .OrderBy(c => c.Name)
            .Select(c => new CategoryRow
            {
                Id = c.Id,
                Name = c.Name,
                Description = c.Description,
                EventCount = _db.Events.Count(e => e.CategoryId == c.Id)
            }).ToListAsync();
        return View(items);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(string? name, string? description)
    {
        name = (name ?? "").Trim();
        if (name.Length == 0 || name.Length > 100)
        {
            TempData["Error"] = "Tên danh mục bắt buộc, tối đa 100 ký tự.";
            return RedirectToAction(nameof(Index));
        }
        if (await _db.Categories.AnyAsync(c => c.Name == name))
        {
            TempData["Error"] = "Danh mục này đã tồn tại.";
            return RedirectToAction(nameof(Index));
        }

        _db.Categories.Add(new Category
        {
            Name = name,
            Slug = Slugify(name),
            Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim()
        });
        await _db.SaveChangesAsync();
        TempData["Success"] = "Đã thêm danh mục.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Update(int id, string? name, string? description)
    {
        name = (name ?? "").Trim();
        if (name.Length == 0 || name.Length > 100)
        {
            TempData["Error"] = "Tên danh mục bắt buộc, tối đa 100 ký tự.";
            return RedirectToAction(nameof(Index));
        }
        var cat = await _db.Categories.FirstOrDefaultAsync(c => c.Id == id);
        if (cat == null) return NotFound();
        if (await _db.Categories.AnyAsync(c => c.Name == name && c.Id != id))
        {
            TempData["Error"] = "Đã có danh mục trùng tên.";
            return RedirectToAction(nameof(Index));
        }

        cat.Name = name;
        cat.Slug = Slugify(name);
        cat.Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        await _db.SaveChangesAsync();
        TempData["Success"] = "Đã cập nhật danh mục.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        if (await _db.Events.AnyAsync(e => e.CategoryId == id))
        {
            TempData["Error"] = "Không xóa được: đang có sự kiện thuộc danh mục này.";
            return RedirectToAction(nameof(Index));
        }
        await _db.Categories.Where(c => c.Id == id).ExecuteDeleteAsync();
        TempData["Success"] = "Đã xóa danh mục.";
        return RedirectToAction(nameof(Index));
    }

    private static string Slugify(string s)
    {
        var sb = new StringBuilder();
        foreach (var ch in s.Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark) sb.Append(ch);
        var t = sb.ToString().Replace('đ', 'd').Replace('Đ', 'D').ToLowerInvariant();
        t = Regex.Replace(t, "[^a-z0-9]+", "-").Trim('-');
        return t.Length == 0 ? "category" : t;
    }
}

public class CategoryRow
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public int EventCount { get; set; }
}
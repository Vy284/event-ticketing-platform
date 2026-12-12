using Checkout.Data;
using Checkout.Models.Common;
using Checkout.Models.Entities;
using Checkout.Models.Enums;
using Checkout.Areas.Admin.Models;
using Checkout.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Checkout.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Policy = "AdminOnly")]
public class UsersController : Controller
{
    private readonly ApplicationDbContext _db;
    public UsersController(ApplicationDbContext db) => _db = db;

    public async Task<IActionResult> Index(string? q, UserRole? role, int page = 1)
    {
        var query = _db.Users.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(q))
        {
            var kw = q.Trim();
            query = query.Where(u => u.FullName.Contains(kw) || u.Email.Contains(kw));
        }
        if (role.HasValue)
        {
            var r = role.Value;
            query = query.Where(u => u.Role == r);
        }

        ViewBag.Q = q;
        ViewBag.Role = role;
        ViewBag.Me = User.GetUserId();

        var result = await query.OrderBy(u => u.Id)
            .Select(u => new UserRowViewModel
            {
                Id = u.Id,
                FullName = u.FullName,
                Email = u.Email,
                Role = u.Role,
                IsActive = u.IsActive,
                CreatedAt = u.CreatedAt
            })
            .ToPagedResultAsync(page, 10);
        return View(result);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SetActive(int id, bool active)
    {
        if (id == User.GetUserId())
        {
            TempData["Error"] = "Không thể tự khóa tài khoản của mình.";
            return RedirectToAction(nameof(Index));
        }

        var target = await _db.Users.FirstOrDefaultAsync(u => u.Id == id);
        if (target == null) return NotFound();
        if (target.Role == UserRole.Admin)
        {
            TempData["Error"] = "Không thể khóa tài khoản Admin khác.";
            return RedirectToAction(nameof(Index));
        }

        target.IsActive = active;
        await _db.SaveChangesAsync();   // người bị khóa sẽ bị đăng xuất ở request kế tiếp
        TempData["Success"] = active ? $"Đã mở khóa {target.Email}." : $"Đã khóa {target.Email}.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> CreateStaff() =>
        View(await FillClientsAsync(new CreateStaffViewModel()));

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateStaff(CreateStaffViewModel m)
    {
        var owner = await _db.Users.AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == m.OwnerClientId && u.Role == UserRole.Client && u.IsActive);
        if (owner == null)
            ModelState.AddModelError(nameof(m.OwnerClientId), "Vui lòng chọn Client chủ hợp lệ.");

        var email = (m.Email ?? "").Trim().ToLowerInvariant();
        if (email.Length > 0 && await _db.Users.AnyAsync(u => u.Email == email))
            ModelState.AddModelError(nameof(m.Email), "Email này đã được sử dụng.");

        if (!ModelState.IsValid) return View(await FillClientsAsync(m));

        _db.Users.Add(new User
        {
            FullName = m.FullName.Trim(),
            Email = email,
            PasswordHash = PasswordHelper.Hash(m.Password),
            Role = UserRole.Staff,
            OwnerClientId = m.OwnerClientId
        });
        await _db.SaveChangesAsync();

        TempData["Success"] = $"Đã tạo Staff {email} cho Client {owner!.FullName}.";
        return RedirectToAction(nameof(Index));
    }

    private async Task<CreateStaffViewModel> FillClientsAsync(CreateStaffViewModel m)
    {
        m.Clients = await _db.Users.AsNoTracking()
            .Where(u => u.Role == UserRole.Client && u.IsActive)
            .OrderBy(u => u.FullName)
            .Select(u => new UserRowViewModel { Id = u.Id, FullName = u.FullName, Email = u.Email })
            .ToListAsync();
        return m;
    }
}
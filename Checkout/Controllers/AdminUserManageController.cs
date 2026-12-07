using System.Security.Cryptography;
using Checkout.Data;
using Checkout.Models.Enums;
using Checkout.Models.ViewModels.Admin;
using Checkout.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace Checkout.Controllers;

[Authorize(Policy = "AdminOnly")]
[Route("AdminUsers")]
public class AdminUserManageController : Controller
{
    private readonly ApplicationDbContext _db;
    public AdminUserManageController(ApplicationDbContext db) => _db = db;

    // ---------- Sửa ----------
    [HttpGet("Edit/{id:int}")]
    public async Task<IActionResult> Edit(int id)
    {
        var u = await _db.Users.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (u == null) return NotFound();
        if (u.Role == UserRole.Admin)
        {
            TempData["Error"] = "Không sửa tài khoản Admin tại đây.";
            return RedirectToAction("Index", "AdminUsers");
        }

        var vm = new EditUserViewModel
        {
            Id = u.Id,
            FullName = u.FullName,
            Email = u.Email,
            Role = u.Role,
            OwnerClientId = u.OwnerClientId,
            IsActive = u.IsActive
        };
        await FillClientsAsync(vm);
        return View(vm);
    }

    [HttpPost("Edit/{id:int}"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, EditUserViewModel vm)
    {
        var target = await _db.Users.FirstOrDefaultAsync(x => x.Id == id);
        if (target == null) return NotFound();
        if (target.Role == UserRole.Admin)
        {
            TempData["Error"] = "Không sửa tài khoản Admin tại đây.";
            return RedirectToAction("Index", "AdminUsers");
        }

        vm.Id = id;
        vm.FullName = (vm.FullName ?? "").Trim();
        vm.Email = (vm.Email ?? "").Trim();

        if (vm.Role == UserRole.Admin)
            ModelState.AddModelError(nameof(vm.Role), "Không thể gán vai trò Admin.");

        if (await _db.Users.AnyAsync(x => x.Id != id && x.Email == vm.Email))
            ModelState.AddModelError(nameof(vm.Email), "Email này đã được dùng.");

        int? owner = vm.Role == UserRole.Staff ? vm.OwnerClientId : null;
        if (vm.Role == UserRole.Staff)
        {
            var ownerOk = owner.HasValue && owner.Value != id &&
                await _db.Users.AnyAsync(x => x.Id == owner.Value && x.Role == UserRole.Client && x.IsActive);
            if (!ownerOk)
                ModelState.AddModelError(nameof(vm.OwnerClientId), "Staff phải thuộc về một Client đang hoạt động.");
        }

        // Client -> Staff chỉ cho phép khi chưa có dữ liệu liên quan
        if (vm.Role != target.Role && target.Role == UserRole.Client)
        {
            var hasData = await _db.Events.AnyAsync(e => e.OrganizerId == id)
                       || await _db.Orders.AnyAsync(o => o.BuyerId == id)
                       || await _db.Users.AnyAsync(x => x.OwnerClientId == id);
            if (hasData)
                ModelState.AddModelError(nameof(vm.Role),
                    "Client này đã có sự kiện, đơn hàng hoặc nhân viên nên không thể đổi vai trò.");
        }

        if (!ModelState.IsValid)
        {
            await FillClientsAsync(vm);
            return View(vm);
        }

        // Đổi chủ quản hoặc rời vai trò Staff -> bỏ các phân công sự kiện cũ
        if (target.Role == UserRole.Staff && (vm.Role != UserRole.Staff || target.OwnerClientId != owner))
        {
            var old = await _db.EventStaff.Where(s => s.StaffId == id).ToListAsync();
            _db.EventStaff.RemoveRange(old);
        }

        target.FullName = vm.FullName;
        target.Email = vm.Email;
        target.Role = vm.Role;
        target.OwnerClientId = owner;
        target.IsActive = vm.IsActive;
        await _db.SaveChangesAsync();

        TempData["Success"] = $"Đã cập nhật tài khoản {target.Email}. Nếu đổi vai trò, người dùng cần đăng nhập lại.";
        return RedirectToAction("Index", "AdminUsers");
    }

    // ---------- Đặt lại mật khẩu (ngẫu nhiên) ----------
    [HttpPost("ResetPassword/{id:int}"), ValidateAntiForgeryToken]
    public async Task<IActionResult> ResetPassword(int id)
    {
        var target = await _db.Users.FirstOrDefaultAsync(x => x.Id == id);
        if (target == null) return NotFound();
        if (target.Role == UserRole.Admin)
        {
            TempData["Error"] = "Không đặt lại mật khẩu cho tài khoản Admin tại đây.";
            return RedirectToAction("Index", "AdminUsers");
        }

        var temp = GenerateTempPassword();
        target.PasswordHash = PasswordHelper.Hash(temp);
        await _db.SaveChangesAsync();

        TempData["TempPwd"] = target.Email + "|" + temp;   // chỉ hiện đúng 1 lần
        return RedirectToAction("Index", "AdminUsers");
    }

    // ---------- Xóa ----------
    [HttpPost("Delete/{id:int}"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        if (id == User.GetUserId())
        {
            TempData["Error"] = "Không thể tự xóa tài khoản của mình.";
            return RedirectToAction("Index", "AdminUsers");
        }

        var target = await _db.Users.FirstOrDefaultAsync(x => x.Id == id);
        if (target == null) return NotFound();
        if (target.Role == UserRole.Admin)
        {
            TempData["Error"] = "Không thể xóa tài khoản Admin.";
            return RedirectToAction("Index", "AdminUsers");
        }

        var hasData = await _db.Events.AnyAsync(e => e.OrganizerId == id)
                   || await _db.Orders.AnyAsync(o => o.BuyerId == id)
                   || await _db.Users.AnyAsync(x => x.OwnerClientId == id);
        if (hasData)
        {
            TempData["Error"] = $"{target.Email} đã có sự kiện, đơn hàng hoặc nhân viên liên kết nên không xóa được. Hãy dùng Khóa.";
            return RedirectToAction("Index", "AdminUsers");
        }

        try
        {
            _db.EventStaff.RemoveRange(await _db.EventStaff.Where(s => s.StaffId == id).ToListAsync());
            _db.EventLikes.RemoveRange(await _db.EventLikes.Where(l => l.UserId == id).ToListAsync());
            _db.OrganizerFollows.RemoveRange(await _db.OrganizerFollows
                .Where(f => f.FollowerId == id || f.OrganizerId == id).ToListAsync());
            _db.WaitingLists.RemoveRange(await _db.WaitingLists.Where(w => w.UserId == id).ToListAsync());
            _db.EventComments.RemoveRange(await _db.EventComments.Where(c => c.UserId == id).ToListAsync());
            _db.Users.Remove(target);
            await _db.SaveChangesAsync();
            TempData["Success"] = $"Đã xóa tài khoản {target.Email}.";
        }
        catch (DbUpdateException)
        {
            _db.ChangeTracker.Clear();
            TempData["Error"] = "Tài khoản còn dữ liệu liên quan nên không xóa được. Hãy dùng Khóa.";
        }
        return RedirectToAction("Index", "AdminUsers");
    }

    // ---------- Xuất Excel người dùng ----------
    [HttpGet("Export")]
    public async Task<IActionResult> Export()
    {
        var rows = await _db.Users.AsNoTracking().OrderBy(u => u.Id)
            .Select(u => new
            {
                u.Id,
                u.FullName,
                u.Email,
                u.Role,
                u.IsActive,
                u.CreatedAt,
                Owner = u.OwnerClient != null ? u.OwnerClient.Email : null
            }).ToListAsync();

        var bytes = ExcelHelper.Build("Người dùng",
            new[] { "ID", "Họ tên", "Email", "Vai trò", "Trạng thái", "Client chủ quản", "Ngày tạo" },
            rows.Select(u => new object?[]
            {
                u.Id, u.FullName, u.Email, u.Role.ToString(),
                u.IsActive ? "Hoạt động" : "Đã khóa", u.Owner, u.CreatedAt
            }));

        return File(bytes, ExcelHelper.ContentType, $"nguoi-dung-{DateTime.Now:yyyyMMdd-HHmm}.xlsx");
    }

    // ---------- Hàm phụ ----------
    private async Task FillClientsAsync(EditUserViewModel vm)
    {
        var list = await _db.Users.AsNoTracking()
            .Where(u => u.Role == UserRole.Client && u.IsActive && u.Id != vm.Id)
            .OrderBy(u => u.FullName)
            .Select(u => new { u.Id, u.FullName, u.Email })
            .ToListAsync();

        vm.Clients = list
            .Select(u => new SelectListItem { Value = u.Id.ToString(), Text = u.FullName + " (" + u.Email + ")" })
            .ToList();
    }

    private static string GenerateTempPassword()
    {
        const string upper = "ABCDEFGHJKLMNPQRSTUVWXYZ";
        const string lower = "abcdefghijkmnpqrstuvwxyz";
        const string digits = "23456789";
        const string symbols = "@#$%";
        const string all = upper + lower + digits;

        var chars = new List<char> { Pick(upper), Pick(lower), Pick(digits), Pick(symbols) };
        while (chars.Count < 10) chars.Add(Pick(all));

        for (var i = chars.Count - 1; i > 0; i--)
        {
            var j = RandomNumberGenerator.GetInt32(i + 1);
            (chars[i], chars[j]) = (chars[j], chars[i]);
        }
        return new string(chars.ToArray());
    }

    private static char Pick(string s) => s[RandomNumberGenerator.GetInt32(s.Length)];
}
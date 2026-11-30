using Checkout.Data;
using Checkout.Models.ViewModels.Account;
using Checkout.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Checkout.Controllers;

[Authorize]
public class ProfileController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly IWebHostEnvironment _env;

    public ProfileController(ApplicationDbContext db, IWebHostEnvironment env)
    {
        _db = db; _env = env;
    }

    public async Task<IActionResult> Index()
    {
        var user = await _db.Users.AsNoTracking().FirstAsync(u => u.Id == User.GetUserId()!.Value);
        return View(new ProfileViewModel
        {
            FullName = user.FullName,
            Email = user.Email,
            Bio = user.Bio,
            AvatarUrl = user.AvatarUrl
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Update(ProfileViewModel vm)
    {
        var user = await _db.Users.FirstAsync(u => u.Id == User.GetUserId()!.Value);

        var hasFile = vm.AvatarFile is { Length: > 0 };
        if (hasFile)
        {
            var (ok, err) = UploadHelper.Validate(vm.AvatarFile!);
            if (!ok) ModelState.AddModelError(nameof(vm.AvatarFile), err!);
        }

        if (!ModelState.IsValid)
        {
            vm.Email = user.Email;
            vm.AvatarUrl = user.AvatarUrl;
            return View("Index", vm);
        }

        user.FullName = vm.FullName.Trim();
        user.Bio = string.IsNullOrWhiteSpace(vm.Bio) ? null : vm.Bio.Trim();
        if (hasFile) user.AvatarUrl = await UploadHelper.SaveAsync(vm.AvatarFile!, _env.WebRootPath, "avatars");
        await _db.SaveChangesAsync();

        // Cấp lại cookie để tên và ảnh trên sidebar cập nhật ngay, giữ nguyên chế độ "nhớ đăng nhập"
        var current = await HttpContext.AuthenticateAsync();
        await AuthHelper.SignInAsync(HttpContext, user, current.Properties?.IsPersistent ?? false);

        TempData["Success"] = "Đã cập nhật hồ sơ.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ChangePassword(ChangePasswordViewModel p)
    {
        if (!ModelState.IsValid)
        {
            TempData["Error"] = string.Join(" ", ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage));
            return RedirectToAction(nameof(Index));
        }

        var user = await _db.Users.FirstAsync(u => u.Id == User.GetUserId()!.Value);
        if (!PasswordHelper.Verify(p.CurrentPassword, user.PasswordHash))
        {
            TempData["Error"] = "Mật khẩu hiện tại không đúng.";
            return RedirectToAction(nameof(Index));
        }

        user.PasswordHash = PasswordHelper.Hash(p.NewPassword);
        await _db.SaveChangesAsync();
        TempData["Success"] = "Đã đổi mật khẩu.";
        return RedirectToAction(nameof(Index));
    }
}
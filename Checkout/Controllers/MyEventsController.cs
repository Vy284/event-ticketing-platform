using Checkout.Models.Enums;
using Checkout.Models.ViewModels.MyEvents;
using Checkout.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Checkout.Controllers;

[Authorize(Policy = "ClientOnly")]
public class MyEventsController : Controller
{
    private readonly IMyEventService _svc;
    private readonly IEventService _events;
    private readonly IWebHostEnvironment _env;

    public MyEventsController(IMyEventService svc, IEventService events, IWebHostEnvironment env)
    {
        _svc = svc; _events = events; _env = env;
    }

    private int UserId => User.GetUserId()!.Value;

    public async Task<IActionResult> Index(EventStatus? status, int page = 1)
    {
        ViewBag.Status = status;
        return View(await _svc.ListAsync(UserId, status, page));
    }

    [HttpGet]
    public async Task<IActionResult> Details(int id)
    {
        var vm = await _svc.GetDetailAsync(UserId, id);
        if (vm == null) return Forbid();
        return View(vm);
    }

    [HttpGet]
    public async Task<IActionResult> Create()
    {
        var vm = new EventFormViewModel
        {
            Categories = await _events.GetCategoriesAsync(),
            TicketTypes = { new TicketTypeFormViewModel() }
        };
        return View(vm);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> Create(EventFormViewModel vm, string? submit)
    {
        vm.Id = null;
        return HandleSaveAsync(vm, submit, nameof(Create));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var vm = await _svc.GetFormAsync(UserId, id);
        if (vm == null) return Forbid();
        if (vm.Status != EventStatus.Draft && vm.Status != EventStatus.Rejected)
        {
            TempData["Error"] = "Sự kiện này không thể sửa nữa.";
            return RedirectToAction(nameof(Details), new { id });
        }
        vm.Categories = await _events.GetCategoriesAsync();
        return View(vm);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> Edit(int id, EventFormViewModel vm, string? submit)
    {
        vm.Id = id;
        return HandleSaveAsync(vm, submit, nameof(Edit));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Submit(int id, string? returnUrl)
    {
        var res = await _svc.SubmitAsync(UserId, id);
        if (res.Forbidden) return Forbid();
        TempData[res.Ok ? "Success" : "Error"] = res.Ok ? "Đã gửi sự kiện cho Admin duyệt." : res.Error;
        return !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl)
            ? Redirect(returnUrl)
            : RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(int id, string? returnUrl)
    {
        var res = await _svc.CancelAsync(UserId, id);
        if (res.Forbidden) return Forbid();
        TempData[res.Ok ? "Success" : "Error"] = res.Ok
            ? "Đã hủy sự kiện. Các đơn và vé liên quan đã bị hủy."
            : res.Error;
        return !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl)
            ? Redirect(returnUrl)
            : RedirectToAction(nameof(Index));
    }

    // ============ GÁN / GỠ STAFF TRONG TRANG CHI TIẾT SỰ KIỆN ============
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> AddStaff(int id, int staffId)
    {
        var res = await _svc.AddStaffToEventAsync(UserId, id, staffId);
        if (res.Forbidden) return Forbid();
        TempData[res.Ok ? "Success" : "Error"] = res.Ok ? "Đã thêm nhân viên soát vé vào sự kiện." : res.Error;
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RemoveStaff(int id, int staffId)
    {
        var res = await _svc.RemoveStaffFromEventAsync(UserId, id, staffId);
        if (res.Forbidden) return Forbid();
        TempData["Success"] = "Đã gỡ nhân viên khỏi sự kiện.";
        return RedirectToAction(nameof(Details), new { id });
    }

    // ============ TRANG QUẢN LÝ STAFF CỦA BTC ============
    [HttpGet]
    public async Task<IActionResult> Staff(string? keyword, int? eventId)
    {
        var vm = await _svc.GetStaffManagementAsync(UserId, keyword, eventId);
        return View(vm);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateStaff([Bind(Prefix = "CreateForm")] CreateStaffByClientViewModel form)
    {
        if (!ModelState.IsValid)
        {
            var err = ModelState.Values.SelectMany(v => v.Errors).FirstOrDefault()?.ErrorMessage
                      ?? "Thông tin tài khoản Staff không hợp lệ.";
            TempData["Error"] = err;
            return RedirectToAction(nameof(Staff));
        }

        var res = await _svc.CreateStaffAsync(UserId, form);
        TempData[res.Ok ? "Success" : "Error"] = res.Ok
            ? $"Đã tạo tài khoản Staff \"{form.FullName}\" ({form.Email})."
            : res.Error;
        return RedirectToAction(nameof(Staff));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleStaffActive(int staffId)
    {
        var res = await _svc.ToggleStaffActiveAsync(UserId, staffId);
        if (res.Forbidden) return Forbid();
        TempData["Success"] = "Đã cập nhật trạng thái tài khoản nhân viên.";
        return RedirectToAction(nameof(Staff));
    }

    private async Task<IActionResult> HandleSaveAsync(EventFormViewModel vm, string? submit, string viewName)
    {
        var hasFile = vm.BannerFile is { Length: > 0 };
        if (hasFile)
        {
            var (ok, err) = UploadHelper.Validate(vm.BannerFile!);
            if (!ok) ModelState.AddModelError(nameof(vm.BannerFile), err!);
        }

        if (!ModelState.IsValid)
        {
            vm.Categories = await _events.GetCategoriesAsync();
            return View(viewName, vm);
        }

        string? bannerUrl = null;
        if (hasFile) bannerUrl = await UploadHelper.SaveAsync(vm.BannerFile!, _env.WebRootPath, "banners");

        var id = await _svc.SaveAsync(UserId, vm, bannerUrl);
        if (id == null) return Forbid();

        if (submit == "submit")
        {
            var res = await _svc.SubmitAsync(UserId, id.Value);
            TempData[res.Ok ? "Success" : "Error"] = res.Ok ? "Đã lưu và gửi sự kiện cho Admin duyệt." : res.Error;
        }
        else
        {
            TempData["Success"] = "Đã lưu bản nháp.";
        }
        return RedirectToAction(nameof(Details), new { id = id.Value });
    }
}
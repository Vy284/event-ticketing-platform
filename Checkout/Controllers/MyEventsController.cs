using Checkout.Models.Enums;
using Checkout.Models.ViewModels.MyEvents;
using Checkout.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Checkout.Controllers;

[Authorize(Roles = "Client")]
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
            return RedirectToAction(nameof(Index));
        }
        vm.Categories = await _events.GetCategoriesAsync();
        return View(vm);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> Edit(int id, EventFormViewModel vm, string? submit)
    {
        vm.Id = id;   // lấy Id từ URL, không tin dữ liệu form
        return HandleSaveAsync(vm, submit, nameof(Edit));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Submit(int id)
    {
        var (ok, error) = await _svc.SubmitAsync(UserId, id);
        TempData[ok ? "Success" : "Error"] = ok ? "Đã gửi sự kiện cho Admin duyệt." : error;
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(int id)
    {
        var (ok, error) = await _svc.CancelAsync(UserId, id);
        TempData[ok ? "Success" : "Error"] = ok
            ? "Đã hủy sự kiện. Các đơn và vé liên quan đã bị hủy."
            : error;
        return RedirectToAction(nameof(Index));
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
            var (ok2, error) = await _svc.SubmitAsync(UserId, id.Value);
            TempData[ok2 ? "Success" : "Error"] = ok2 ? "Đã lưu và gửi sự kiện cho Admin duyệt." : error;
        }
        else
        {
            TempData["Success"] = "Đã lưu bản nháp.";
        }
        return RedirectToAction(nameof(Index));
    }
}
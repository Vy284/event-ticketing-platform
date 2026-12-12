using Checkout.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Checkout.Controllers;

[Authorize(Roles = "Client")]
[Route("MyEvents/{id:int}/Staff")]
public class EventStaffController : Controller
{
    private readonly IEventStaffService _svc;
    public EventStaffController(IEventStaffService svc) => _svc = svc;

    private int UserId => User.GetUserId()!.Value;

    [HttpGet("")]
    public async Task<IActionResult> Index(int id)
    {
        var vm = await _svc.GetAsync(UserId, id);
        if (vm == null) return Forbid();
        return View(vm);
    }

    [HttpPost("Add"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Add(int id, int staffId)
    {
        var (ok, error) = await _svc.AddAsync(UserId, id, staffId);
        TempData[ok ? "Success" : "Error"] = ok ? "Đã gán Staff cho sự kiện." : error;
        return RedirectToAction(nameof(Index), new { id });
    }

    [HttpPost("Remove"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Remove(int id, int staffId)
    {
        var (ok, error) = await _svc.RemoveAsync(UserId, id, staffId);
        TempData[ok ? "Success" : "Error"] = ok ? "Đã gỡ Staff khỏi sự kiện." : error;
        return RedirectToAction(nameof(Index), new { id });
    }
}
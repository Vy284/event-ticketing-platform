using Checkout.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Checkout.Controllers;

[Authorize(Policy = "StaffOnly")]
public class CheckInController : Controller
{
    private readonly ICheckInService _svc;
    public CheckInController(ICheckInService svc) => _svc = svc;

    public async Task<IActionResult> Index()
    {
        var events = await _svc.GetAssignedEventsAsync(User.GetUserId()!.Value);
        return View(events);
    }
}
using Checkout.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Checkout.Controllers.Api;

[ApiController]
[Route("api/checkin")]
[Authorize(Policy = "StaffOnly")]
public class CheckInApiController : ControllerBase
{
    private readonly ICheckInService _svc;
    public CheckInApiController(ICheckInService svc) => _svc = svc;

    [HttpPost("scan")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Scan([FromBody] CheckInRequest req) =>
        Ok(await _svc.CheckInAsync(User.GetUserId()!.Value, req));
}
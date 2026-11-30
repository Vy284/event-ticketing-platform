using Checkout.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Checkout.Controllers.Api;

public class ScanRequest { public string? TicketCode { get; set; } }

[ApiController]
[Route("api/checkin")]
[Authorize(Roles = "Staff")]
public class CheckInApiController : ControllerBase
{
    private readonly ICheckInService _svc;
    public CheckInApiController(ICheckInService svc) => _svc = svc;

    [HttpPost("scan")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Scan([FromBody] ScanRequest req) =>
        Ok(await _svc.CheckInAsync(User.GetUserId()!.Value, req.TicketCode));
}
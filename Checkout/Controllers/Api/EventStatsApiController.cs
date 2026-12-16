using Checkout.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Checkout.Controllers.Api;

[ApiController]
[Route("api/events")]
[Authorize(Policy = "ClientOnly")]
public class EventStatsApiController : ControllerBase
{
    private readonly IEventReportService _reports;
    public EventStatsApiController(IEventReportService reports) => _reports = reports;

    [HttpGet("{id:int}/stats")]
    public async Task<IActionResult> GetStats(int id)
    {
        var stats = await _reports.GetStatsAsync(User.GetUserId()!.Value, id);
        if (stats == null) return Forbid();
        return Ok(stats);
    }
}
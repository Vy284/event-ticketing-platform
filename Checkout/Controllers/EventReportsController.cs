using Checkout.Models.Enums;
using Checkout.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Checkout.Controllers;

[Authorize(Policy = "ClientOnly")]
public class EventReportsController : Controller
{
    private readonly IEventReportService _reports;
    public EventReportsController(IEventReportService reports) => _reports = reports;

    private int UserId => User.GetUserId()!.Value;

    [HttpGet]
    public async Task<IActionResult> Dashboard(int id)
    {
        var vm = await _reports.GetDashboardAsync(UserId, id);
        if (vm == null) return Forbid();
        return View(vm);
    }

    [HttpGet]
    public async Task<IActionResult> Orders(int id, OrderStatus? status, int page = 1)
    {
        var vm = await _reports.GetOrdersReportAsync(UserId, id, status, page);
        if (vm == null) return Forbid();
        return View(vm);
    }

    [HttpGet]
    public async Task<IActionResult> Attendees(int id, string? keyword, string? checkedIn, int page = 1)
    {
        var vm = await _reports.GetAttendeesReportAsync(UserId, id, keyword, checkedIn, page);
        if (vm == null) return Forbid();
        return View(vm);
    }

    [HttpGet]
    public async Task<IActionResult> ExportSales(int id)
    {
        var file = await _reports.ExportSalesExcelAsync(UserId, id);
        if (file == null) return Forbid();
        return File(file.Value.Content,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            file.Value.FileName);
    }

    [HttpGet]
    public async Task<IActionResult> ExportAttendees(int id)
    {
        var file = await _reports.ExportAttendeesExcelAsync(UserId, id);
        if (file == null) return Forbid();
        return File(file.Value.Content,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            file.Value.FileName);
    }
}
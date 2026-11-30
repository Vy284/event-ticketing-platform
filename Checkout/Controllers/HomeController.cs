using System.Diagnostics;
using Checkout.Models;
using Checkout.Models.ViewModels.Events;
using Checkout.Services;
using Microsoft.AspNetCore.Mvc;

namespace Checkout.Controllers;

public class HomeController : Controller
{
    private readonly IEventService _events;
    public HomeController(IEventService events) => _events = events;

    public async Task<IActionResult> Index()
    {
        var vm = new HomeViewModel
        {
            Categories = await _events.GetCategoriesAsync(),
            Upcoming = await _events.GetUpcomingAsync(8, User.GetUserId())
        };
        return View(vm);
    }

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error() =>
        View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
}
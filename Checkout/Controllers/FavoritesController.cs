using Checkout.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Checkout.Controllers;

[Authorize(Roles = "Client")]
public class FavoritesController : Controller
{
    private readonly IEventService _events;
    public FavoritesController(IEventService events) => _events = events;

    public async Task<IActionResult> Index(int page = 1) =>
        View(await _events.GetLikedAsync(User.GetUserId()!.Value, page));
}
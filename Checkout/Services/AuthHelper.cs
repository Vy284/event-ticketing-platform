using System.Security.Claims;
using Checkout.Models.Entities;
using Checkout.Models.Enums;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace Checkout.Services;

public static class AuthHelper
{
    public static Task SignInAsync(HttpContext ctx, User u, bool persistent)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, u.Id.ToString()),
            new(ClaimTypes.Name, u.FullName),
            new(ClaimTypes.Email, u.Email),
            new(ClaimTypes.Role, u.Role.ToString()),
            new("avatar", u.AvatarUrl ?? string.Empty)
        };
        var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
        return ctx.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme,
            new ClaimsPrincipal(identity),
            new AuthenticationProperties { IsPersistent = persistent });
    }

    public static string HomeFor(UserRole role) => role switch
    {
        UserRole.Admin => "/Admin/Events/Pending",
        UserRole.Staff => "/CheckIn",
        _ => "/"
    };
}
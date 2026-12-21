using Microsoft.AspNetCore.Mvc;

namespace Legacy.Controllers;

public class HomeController : Controller
{
    // GET / — landing page plus request diagnostics, so you can SEE what the legacy app
    // receives on its own subdomain (and inside the shell's iframe).
    public IActionResult Index()
    {
        // A cookie scoped to this app, proving cookies round-trip inside the iframe (same site as
        // the shell, so SameSite=Lax cookies are still sent).
        var visits = int.TryParse(Request.Cookies["legacy_visits"], out var v) ? v + 1 : 1;
        Response.Cookies.Append("legacy_visits", visits.ToString(), new CookieOptions
        {
            Path = "/",
            HttpOnly = true,
            SameSite = SameSiteMode.Lax,
        });
        ViewData["Visits"] = visits;
        return View();
    }
}

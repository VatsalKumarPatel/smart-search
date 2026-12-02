using Microsoft.AspNetCore.Mvc;

namespace Legacy.Controllers;

public class HomeController : Controller
{
    // GET /legacy/ — landing page plus request diagnostics, so you can SEE what the legacy app
    // receives when it sits behind the gateway (and inside the shell's iframe).
    public IActionResult Index()
    {
        // A cookie scoped to this app's path, proving cookies round-trip through the gateway
        // and inside the iframe.
        var visits = int.TryParse(Request.Cookies["legacy_visits"], out var v) ? v + 1 : 1;
        Response.Cookies.Append("legacy_visits", visits.ToString(), new CookieOptions
        {
            Path = Request.PathBase.HasValue ? Request.PathBase.Value : "/",
            HttpOnly = true,
            SameSite = SameSiteMode.Lax,
        });
        ViewData["Visits"] = visits;
        return View();
    }
}

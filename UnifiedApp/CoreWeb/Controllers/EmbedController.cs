using Microsoft.AspNetCore.Mvc;

namespace CoreWeb.Controllers;

// GET /embed?src=/legacy/orders
//
// Shows a page from a LEGACY app (one that can't be rebuilt as an htmx fragment) in an iframe,
// inside the normal shell. Any menu item or link can open one:
//   <a href="#" hx-get="/embed?src=/legacy/orders/details/1002" hx-target="#main-content">...</a>
//
// The iframe src is a path on the SAME origin (the gateway), so the legacy app is same-origin:
// cookies flow, X-Frame-Options: SAMEORIGIN allows it, and the shell and legacy page can talk
// through postMessage (see wwwroot/js/pages/legacy-frame.js).
public class EmbedController : Controller
{
    // Only these gateway paths may be framed. Without an allow-list, ?src= could be pointed
    // anywhere. Add a prefix here for each legacy app you put behind the gateway.
    private static readonly string[] AllowedPrefixes = { "/legacy" };

    public IActionResult Index(string? src)
    {
        src = string.IsNullOrWhiteSpace(src) ? "/legacy/" : src.Trim();
        if (!IsAllowed(src)) return BadRequest("src must be a path under an allowed legacy prefix");

        ViewData["Src"] = src;
        return View();
    }

    private static bool IsAllowed(string src)
    {
        // Must be a plain same-origin path: no scheme, no protocol-relative "//host", no
        // backslashes (some browsers treat "\" as "/"), and no ".." walking out of the prefix.
        if (!src.StartsWith('/') || src.StartsWith("//") || src.Contains('\\') || src.Contains("..")) return false;
        var path = src.Split('?', '#')[0];
        return AllowedPrefixes.Any(p =>
            path.Equals(p, StringComparison.OrdinalIgnoreCase) ||
            path.StartsWith(p + "/", StringComparison.OrdinalIgnoreCase));
    }
}

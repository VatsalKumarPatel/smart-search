using Microsoft.AspNetCore.Mvc;
using Shared.Ui.Hosting;

namespace CoreWeb.Controllers;

// GET /embed?src=/orders/details/1002
//
// Shows a page from a LEGACY app (one that can't be rebuilt as an htmx fragment) in an iframe,
// inside the normal shell. Any menu item or link can open one:
//   <a href="#" hx-get="/embed?src=/orders/details/1002" hx-target="#main-content">...</a>
//
// `src` is a PATH on the legacy app. The iframe URL is built here from the configured legacy
// origin (Platform:Apps:legacy), so ?src= can never point at another site. The legacy app lives
// on its own subdomain: same SITE as the shell (cookies still flow) but a different ORIGIN, so
// it must allow framing by the shell (CSP frame-ancestors) and the shell and the legacy page talk
// through postMessage with explicit origin checks (see wwwroot/js/pages/legacy-frame.js).
public class EmbedController : Controller
{
    private readonly IAppUrls _urls;
    public EmbedController(IAppUrls urls) => _urls = urls;

    public IActionResult Index(string? src)
    {
        src = string.IsNullOrWhiteSpace(src) ? "/" : src.Trim();
        if (!IsPlainPath(src)) return BadRequest("src must be a plain path on the legacy app");

        ViewData["Src"] = _urls.For("legacy", src);
        ViewData["LegacyOrigin"] = _urls.Origin("legacy");
        return View();
    }

    // A plain path: no scheme, no protocol-relative "//host", no backslashes (some browsers treat
    // "\" as "/"), no ".." walking around.
    private static bool IsPlainPath(string src) =>
        src.StartsWith('/') && !src.StartsWith("//") && !src.Contains('\\') && !src.Contains("..");
}

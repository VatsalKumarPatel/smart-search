using Legacy.Data;
using Microsoft.AspNetCore.Mvc;

namespace Legacy.Controllers;

public class OrdersController : Controller
{
    // GET /legacy/orders
    public IActionResult Index(string? status)
    {
        var orders = OrderStore.All();
        if (!string.IsNullOrEmpty(status)) orders = orders.Where(o => o.Status == status).ToList();
        ViewData["Status"] = status;
        return View(orders);
    }

    // GET /legacy/orders/details/1002
    public IActionResult Details(int id, bool saved = false)
    {
        var o = OrderStore.Get(id);
        if (o is null) return NotFound();
        ViewData["Saved"] = saved;
        return View(o);
    }

    // GET /legacy/orders/edit/1002
    public IActionResult Edit(int id)
    {
        var o = OrderStore.Get(id);
        return o is null ? NotFound() : View(o);
    }

    // POST /legacy/orders/edit/1002 — classic full-page form post, then Post/Redirect/Get.
    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult Edit(int id, int quantity, string status)
    {
        if (quantity < 1 || quantity > 99 || !OrderStore.Statuses.Contains(status))
        {
            ModelState.AddModelError("", "Quantity must be 1-99 and status must be valid.");
            var current = OrderStore.Get(id);
            return current is null ? NotFound() : View(current);
        }
        if (OrderStore.Update(id, quantity, status) is null) return NotFound();

        // Many old apps build ABSOLUTE redirect URLs from the incoming Host header. Behind a
        // proxy that host would be the internal one (localhost:5005), and the browser would
        // leave the gateway. The gateway's "legacy" route forwards the ORIGINAL host
        // (RequestHeaderOriginalHost), so this resolves to the public address.
        // The scheme needs the same care: TLS ends at Akamai or the load balancer, so this app
        // sees plain "http". This app deliberately has no forwarded-headers middleware (old apps
        // usually can't add it), so it reads the Gateway's X-Forwarded-Proto itself: the
        // one-line fix a real legacy app needs. Without it, an https:// page redirects to
        // http://. Relative redirects avoid the problem entirely.
        var proto = Request.Headers["X-Forwarded-Proto"].ToString().Split(',')[0].Trim();
        var scheme = proto is "http" or "https" ? proto : Request.Scheme;
        var url = $"{scheme}://{Request.Host}{Request.PathBase}/orders/details/{id}?saved=true";
        return Redirect(url);
    }
}

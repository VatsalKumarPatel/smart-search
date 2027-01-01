using Microsoft.AspNetCore.Mvc;

namespace Billing.Controllers;

[Route("views")]
[ResponseCache(Duration = 60, Location = ResponseCacheLocation.Client)]
public sealed class BillingController(IReadOnlyDictionary<string, PageDefinition> pages) : Controller
{
    [HttpGet("invoices")]
    public IActionResult Invoices() => PartialView(pages["invoices"]);

    [HttpGet("payments")]
    public IActionResult Payments() => PartialView(pages["payments"]);

    [HttpGet("refunds")]
    public IActionResult Refunds() => PartialView(pages["refunds"]);
}

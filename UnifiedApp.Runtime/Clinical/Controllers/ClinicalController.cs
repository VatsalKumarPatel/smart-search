using Microsoft.AspNetCore.Mvc;

namespace Clinical.Controllers;

[Route("views")]
[ResponseCache(Duration = 60, Location = ResponseCacheLocation.Client)]
public sealed class ClinicalController(IReadOnlyDictionary<string, PageDefinition> pages) : Controller
{
    [HttpGet("visits")]
    public IActionResult Visits() => PartialView(pages["visits"]);

    [HttpGet("referrals")]
    public IActionResult Referrals() => PartialView(pages["referrals"]);

    [HttpGet("tasks")]
    public IActionResult Tasks() => PartialView(pages["tasks"]);
}

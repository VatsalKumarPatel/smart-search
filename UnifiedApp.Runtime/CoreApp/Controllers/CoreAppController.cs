using Microsoft.AspNetCore.Mvc;

namespace CoreApp.Controllers;

[Route("views")]
[ResponseCache(Duration = 60, Location = ResponseCacheLocation.Client)]
public sealed class CoreAppController(IReadOnlyDictionary<string, PageDefinition> pages) : Controller
{
    [HttpGet("team")]
    public IActionResult Team() => PartialView(pages["team"]);

    [HttpGet("departments")]
    public IActionResult Departments() => PartialView(pages["departments"]);

    [HttpGet("locations")]
    public IActionResult Locations() => PartialView(pages["locations"]);
}

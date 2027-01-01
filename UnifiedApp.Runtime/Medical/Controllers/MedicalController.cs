using Microsoft.AspNetCore.Mvc;

namespace Medical.Controllers;

[Route("views")]
[ResponseCache(Duration = 60, Location = ResponseCacheLocation.Client)]
public sealed class MedicalController(IReadOnlyDictionary<string, PageDefinition> pages) : Controller
{
    [HttpGet("records")]
    public IActionResult Records() => PartialView(pages["records"]);

    [HttpGet("prescriptions")]
    public IActionResult Prescriptions() => PartialView(pages["prescriptions"]);

    [HttpGet("tests")]
    public IActionResult Tests() => PartialView(pages["tests"]);
}

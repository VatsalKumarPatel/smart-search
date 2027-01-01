using Microsoft.AspNetCore.Mvc;

namespace Platform.Controllers;

public sealed class ComponentsController : Controller
{
    // Public, identical markup for all hosts. No page data or credentials.
    [HttpGet("/ui/v1/crud-table")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public IActionResult CrudTable() => PartialView("_CrudTable");
}

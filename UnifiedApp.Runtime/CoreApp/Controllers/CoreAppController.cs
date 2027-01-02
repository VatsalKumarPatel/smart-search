using Microsoft.AspNetCore.Mvc;

namespace CoreApp.Controllers;

[Route("views")]
public sealed class CoreAppController : WorkspaceController
{
    [WorkspacePage("team member", "Full name", "Role", "On duty", "Off duty", "On leave", Primary = true)]
    public IActionResult Team() => Render();

    [WorkspacePage("department", "Department", "Lead", "Open", "Limited", "Closed")]
    public IActionResult Departments() => Render();

    [WorkspacePage("location", "Site name", "City", "Active", "Opening", "Inactive")]
    public IActionResult Locations() => Render();
}

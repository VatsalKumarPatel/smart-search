using Microsoft.AspNetCore.Mvc;

namespace Clinical.Controllers;

[Route("views")]
public sealed class ClinicalController : WorkspaceController
{
    [WorkspacePage("visit", "Visit reference", "Department", "Scheduled", "Completed", "Cancelled", Primary = true)]
    public IActionResult Visits() => Render();

    [WorkspacePage("referral", "Referral reference", "Specialty", "Sent", "Accepted", "Closed")]
    public IActionResult Referrals() => Render();

    [WorkspacePage("handoff", "Reference", "Detail", "Ready", RazorOnly = true)]
    public IActionResult Handoff() => Render();

    [WorkspacePage("task", "Task", "Owner", "Open", "In progress", "Done")]
    public IActionResult Tasks() => Render();
}

using Microsoft.AspNetCore.Mvc;

namespace Medical.Controllers;

[Route("views")]
public sealed class MedicalController : WorkspaceController
{
    [WorkspacePage("record", "Record reference", "Document type", "In review", "Filed", "Draft", Primary = true)]
    public IActionResult Records() => Render();

    [WorkspacePage("prescription", "Prescription reference", "Pharmacy", "Draft", "Issued", "Archived")]
    public IActionResult Prescriptions() => Render();

    [WorkspacePage("test", "Test reference", "Laboratory", "Ordered", "In progress", "Reported")]
    public IActionResult Tests() => Render();
}

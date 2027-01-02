using Microsoft.AspNetCore.Mvc;

namespace Billing.Controllers;

[Route("views")]
public sealed class BillingController : WorkspaceController
{
    [WorkspacePage("invoice", "Invoice number", "Amount (\u20b9)", "Pending", "Paid", "Overdue", Primary = true, Money = true)]
    public IActionResult Invoices() => Render();

    [WorkspacePage("payment", "Payment reference", "Amount (\u20b9)", "Received", "Processing", "Failed", Money = true)]
    public IActionResult Payments() => Render();

    [WorkspacePage("refund", "Refund reference", "Amount (\u20b9)", "Requested", "Approved", "Sent", Money = true)]
    public IActionResult Refunds() => Render();
}

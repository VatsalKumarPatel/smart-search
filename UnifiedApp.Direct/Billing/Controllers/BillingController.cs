using Microsoft.AspNetCore.Mvc;
using Billing.Data;

namespace Billing.Controllers;

public class BillingController : Controller
{
    public IActionResult Index()    => View();
    public IActionResult Invoices() => View(InvoiceStore.All());
}

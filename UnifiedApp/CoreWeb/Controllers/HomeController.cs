using Microsoft.AspNetCore.Mvc;

namespace CoreWeb.Controllers;

public class HomeController : Controller
{
    // GET "/"  -> full shell (first load) OR just the content (htmx click on Home)
    public IActionResult Index() => View();
}

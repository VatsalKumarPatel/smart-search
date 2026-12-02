using Microsoft.AspNetCore.Mvc;

namespace CoreWeb.Controllers;

public class LiveController : Controller
{
    // GET /live — shows notifications arriving over the shell's SSE connection, and lets you
    // publish one to every connected tab.
    public IActionResult Index() => View();
}

using Microsoft.AspNetCore.Mvc;

public sealed class HomeController(IWebHostEnvironment env) : Controller
{
    [HttpGet("/")]
    [HttpGet("/work/{module}/{page?}")]
    public IActionResult Index()
    {
        Response.Headers.CacheControl = "no-store";
        var path = Path.Combine(env.WebRootPath, "dist", "shell.json");
        return View(System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(
            System.IO.File.ReadAllText(path)));
    }
}

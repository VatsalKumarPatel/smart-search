using Microsoft.AspNetCore.Mvc;

public sealed class HomeController(IWebHostEnvironment env) : Controller
{
    [HttpGet("/")]
    [HttpGet("/work/{module}/{page?}")]
    public IActionResult Index()
    {
        Response.Headers.CacheControl = "no-store";
        var path = Path.Combine(env.WebRootPath, "dist", "shell.json");
        var model = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(
            System.IO.File.ReadAllText(path))!;
        var dist = Path.GetDirectoryName(path)!;
        model["initial"] = System.IO.File.ReadAllText(Path.Combine(dist,"initial.html"));
        model["critical"] = System.IO.File.ReadAllText(Path.Combine(dist,"critical.css"));
        return View(model);
    }
}

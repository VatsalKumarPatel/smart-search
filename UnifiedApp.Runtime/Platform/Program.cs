using Microsoft.AspNetCore.Mvc;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddControllersWithViews();
var app = builder.Build();
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = ctx => ctx.Context.Response.Headers.CacheControl =
        ctx.File.Name.EndsWith(".json") ? "no-cache" : "public,max-age=31536000,immutable"
});
app.MapControllers();
app.Run();

public sealed class HomeController(IWebHostEnvironment env) : Controller
{
    [HttpGet("/")]
    [HttpGet("/work/{module}")]
    public IActionResult Index()
    {
        Response.Headers.CacheControl = "no-store";
        var path = Path.Combine(env.WebRootPath, "dist", "manifest.json");
        return View(System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(
            System.IO.File.ReadAllText(path)));
    }
}

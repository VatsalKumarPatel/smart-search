using Shared.Ui.Hosting;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseUrls("http://localhost:5002");   // reached by the browser at http://clinical.localtest.me:5002
builder.AddPlatform();                                // public URLs of every app, CORS for the shell, forwarded headers
builder.Services.AddControllersWithViews();

var app = builder.Build();
app.UsePlatform();       // forwarded headers, then CORS (before static files: page scripts are import()ed cross-origin)
app.UseStaticFiles();    // this app's own JS (/js/pages/...) and the Shared.Ui RCL assets
app.UseShellOnly();      // a direct browser visit is sent to the shell; htmx calls pass through
// No UsePathBase: this app owns its whole subdomain, so its routes start at "/".
app.MapControllerRoute(
    name: "default",
    pattern: "{action=Index}/{id?}",
    defaults: new { controller = "Clinical" });
app.Run();

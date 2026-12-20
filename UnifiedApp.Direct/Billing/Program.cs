using Shared.Ui.Hosting;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseUrls("http://localhost:5003");   // reached by the browser at http://billing.localtest.me:5003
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
    defaults: new { controller = "Billing" });
app.Run();

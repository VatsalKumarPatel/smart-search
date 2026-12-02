var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseUrls("http://localhost:5003");
builder.Services.AddControllersWithViews();

var app = builder.Build();
app.UsePathBase("/billing");   // this app lives behind /billing at the gateway
app.UseStaticFiles();
app.MapControllerRoute(
    name: "default",
    pattern: "{action=Index}/{id?}",
    defaults: new { controller = "Billing" });
app.Run();

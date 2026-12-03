using Shared.Ui.Hosting;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseUrls("http://localhost:5004");   // localhost only: reached through the Gateway, never directly
builder.Services.AddControllersWithViews();

var app = builder.Build();
app.UseGatewayForwardedHeaders();   // real scheme, host and client IP from the Gateway
app.UsePathBase("/medical");   // this app lives behind /medical at the gateway
app.UseStaticFiles();
app.MapControllerRoute(
    name: "default",
    pattern: "{action=Index}/{id?}",
    defaults: new { controller = "Medical" });
app.Run();

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseUrls("http://localhost:5004");
builder.Services.AddControllersWithViews();

var app = builder.Build();
app.UsePathBase("/medical");   // this app lives behind /medical at the gateway
app.UseStaticFiles();
app.MapControllerRoute(
    name: "default",
    pattern: "{action=Index}/{id?}",
    defaults: new { controller = "Medical" });
app.Run();

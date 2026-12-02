var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseUrls("http://localhost:5002");
builder.Services.AddControllersWithViews();

var app = builder.Build();
app.UsePathBase("/clinical");   // so /clinical/patients maps to the Patients action
app.UseStaticFiles();
app.MapControllerRoute(
    name: "default",
    pattern: "{action=Index}/{id?}",
    defaults: new { controller = "Clinical" });
app.Run();

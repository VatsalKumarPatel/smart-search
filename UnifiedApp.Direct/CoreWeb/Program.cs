using CoreWeb.Realtime;
using Shared.Ui.Hosting;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseUrls("http://localhost:5001");   // the SHELL: users open http://app.localtest.me:5001
builder.AddPlatform();                              // public URLs of every app, CORS, forwarded headers
builder.Services.AddControllersWithViews();

// Live notifications (SSE). In-memory = single server only; see NotificationBus.cs for
// what to swap in when CoreWeb runs on several servers behind the load balancer.
builder.Services.AddSingleton<INotificationBus, InMemoryNotificationBus>();

var app = builder.Build();
app.UsePlatform();      // real scheme/host/client IP from the load balancer, then CORS
app.UseStaticFiles();   // serves the RCL assets (/_content/Shared.Ui/...)
app.MapSse();           // /sse/notifications, /sse/publish, /sse/stats  (same origin as the shell page)
app.MapControllerRoute("default", "{controller=Home}/{action=Index}/{id?}");
app.Run();

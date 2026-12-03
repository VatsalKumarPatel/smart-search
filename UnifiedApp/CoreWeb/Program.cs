using CoreWeb.Realtime;
using Shared.Ui.Hosting;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseUrls("http://localhost:5001");   // internal port; users never see this
builder.Services.AddControllersWithViews();

// Live notifications (SSE). In-memory = single server only; see NotificationBus.cs for
// what to swap in when CoreWeb runs on several servers behind the load balancer.
builder.Services.AddSingleton<INotificationBus, InMemoryNotificationBus>();

var app = builder.Build();
app.UseGatewayForwardedHeaders();   // real scheme, host and client IP from the Gateway
app.UseStaticFiles();   // serves the RCL assets (/_content/Shared.Ui/...)
app.MapSse();           // /sse/notifications, /sse/publish, /sse/stats
app.MapControllerRoute("default", "{controller=Home}/{action=Index}/{id?}");
app.Run();

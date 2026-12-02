// A stand-in for a LEGACY app: its own look, its own layout, full-page navigation and form
// posts. The shell shows its pages in an iframe (CoreWeb /embed?src=/legacy/...).
var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseUrls("http://localhost:5005");   // internal port; users never see this
builder.Services.AddControllersWithViews();

var app = builder.Build();

// Plays the role of an IIS virtual directory (/legacy). The app's OWN links (~/, Url.Action,
// tag helpers) then include /legacy, so the gateway sends them back here. A legacy app that
// hard-codes root links like "/Orders" would instead hit the gateway's CoreWeb catch-all.
// That's the #1 thing to check when you bring a real legacy app behind the gateway.
app.UsePathBase("/legacy");

// Legacy apps usually send anti-framing headers. SAMEORIGIN / 'self' still allow the shell to
// frame these pages, because the browser only ever sees ONE origin: the gateway.
app.Use(async (ctx, next) =>
{
    ctx.Response.Headers["X-Frame-Options"] = "SAMEORIGIN";
    ctx.Response.Headers["Content-Security-Policy"] = "frame-ancestors 'self'";
    await next();
});

app.UseStaticFiles();
app.MapControllerRoute("default", "{controller=Home}/{action=Index}/{id?}");
app.Run();

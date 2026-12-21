// A stand-in for a LEGACY app: its own look, its own layout, full-page navigation and form
// posts. The shell shows its pages in an iframe (CoreWeb /embed?src=/orders).
//
// It now owns a whole subdomain (http://legacy.localtest.me:5005), so there is no UsePathBase and
// it can keep hard-coded root links like "/Orders": the thing that was the #1 risk behind a
// path-based gateway no longer exists.
var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseUrls("http://localhost:5005");   // reached at http://legacy.localtest.me:5005
builder.Services.AddControllersWithViews();

var app = builder.Build();
var shellOrigin = (app.Configuration["Platform:Shell"] ?? "http://app.localtest.me:5001").TrimEnd('/');

// A legacy app usually sends anti-framing headers. X-Frame-Options: SAMEORIGIN would now BLOCK
// the shell (a different origin, even though the same site), and X-Frame-Options has no way to
// name one allowed origin. So: drop it and use CSP frame-ancestors with the shell's origin. Nobody
// else can frame these pages.
app.Use(async (ctx, next) =>
{
    ctx.Response.Headers["Content-Security-Policy"] = $"frame-ancestors {shellOrigin}";
    await next();
});

app.UseStaticFiles();
app.MapControllerRoute("default", "{controller=Home}/{action=Index}/{id?}");
app.Run();

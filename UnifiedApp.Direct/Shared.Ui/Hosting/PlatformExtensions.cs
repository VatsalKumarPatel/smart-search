using System.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Shared.Ui.Hosting;

public static class PlatformExtensions
{
    public const string CorsPolicy = "platform-shell";

    // The htmx response headers the shell must be able to read from a cross-origin response.
    // Browsers hide every non-simple response header unless it is listed here.
    private static readonly string[] HtmxResponseHeaders =
    {
        "HX-Location", "HX-Push-Url", "HX-Redirect", "HX-Refresh", "HX-Replace-Url",
        "HX-Reswap", "HX-Retarget", "HX-Reselect", "HX-Trigger", "HX-Trigger-After-Settle",
        "HX-Trigger-After-Swap",
    };

    /// <summary>
    /// Registers: Platform options, IAppUrls, the AppUrl tag helper's dependencies, a CORS policy
    /// that lets ONLY the shell call this app (with cookies), and forwarded-headers options for
    /// the load balancer in front of this app.
    /// </summary>
    public static WebApplicationBuilder AddPlatform(this WebApplicationBuilder builder)
    {
        builder.Services.Configure<PlatformOptions>(builder.Configuration.GetSection(PlatformOptions.SectionName));
        builder.Services.AddSingleton<IAppUrls, AppUrls>();

        var platform = builder.Configuration.GetSection(PlatformOptions.SectionName).Get<PlatformOptions>() ?? new();
        builder.Services.AddCors(o => o.AddPolicy(CorsPolicy, p => p
            .WithOrigins(platform.Shell.TrimEnd('/'))
            .AllowCredentials()                    // the session cookie travels with every htmx call
            .AllowAnyHeader()                      // HX-Request, HX-Target, HX-Current-URL, ...
            .AllowAnyMethod()
            .WithExposedHeaders(HtmxResponseHeaders)
            .SetPreflightMaxAge(TimeSpan.FromMinutes(10))));   // fewer OPTIONS round-trips

        // Same idea as the old Gateway: only the load balancer's IPs may set X-Forwarded-*.
        builder.Services.Configure<ForwardedHeadersOptions>(o =>
        {
            o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost;
            var section = builder.Configuration.GetSection("ForwardedHeaders");
            foreach (var ip in section.GetSection("KnownProxies").Get<string[]>() ?? [])
                o.KnownProxies.Add(IPAddress.Parse(ip));
            foreach (var cidr in section.GetSection("KnownNetworks").Get<string[]>() ?? [])
            {
                var parts = cidr.Split('/');
                o.KnownNetworks.Add(new Microsoft.AspNetCore.HttpOverrides.IPNetwork(IPAddress.Parse(parts[0]), int.Parse(parts[1])));
            }
            o.ForwardLimit = section.GetValue<int?>("ForwardLimit") ?? 1;
        });
        return builder;
    }

    /// <summary>
    /// First in the pipeline: real scheme/host/client IP from the load balancer, then CORS.
    /// CORS must come BEFORE UseStaticFiles so the page-script modules (dynamic import) are
    /// served with Access-Control-Allow-Origin as well.
    /// </summary>
    public static WebApplication UsePlatform(this WebApplication app)
    {
        app.UseForwardedHeaders();
        app.UseCors(CorsPolicy);
        return app;
    }

    /// <summary>
    /// A module is only meant to be shown inside the shell. If someone opens a module URL directly
    /// in the browser (bookmark, refresh, pasted link) there is no shell around it, so send them
    /// to the shell with "?go=app/path". Place AFTER UseStaticFiles, BEFORE the controller route.
    /// htmx calls (header HX-Request) pass through untouched.
    /// </summary>
    public static WebApplication UseShellOnly(this WebApplication app)
    {
        app.Use(async (ctx, next) =>
        {
            // The same URL answers differently for htmx and for a browser, so caches must know.
            ctx.Response.Headers.Append("Vary", "HX-Request");

            var isDocumentRequest = HttpMethods.IsGet(ctx.Request.Method)
                                    && !ctx.Request.Headers.ContainsKey("HX-Request");
            if (!isDocumentRequest) { await next(); return; }

            var platform = ctx.RequestServices.GetRequiredService<IOptions<PlatformOptions>>().Value;
            var path = (ctx.Request.Path.HasValue ? ctx.Request.Path.Value!.TrimStart('/') : "") + ctx.Request.QueryString;
            var go = $"{platform.Self}/{path}";
            ctx.Response.Redirect($"{platform.Shell.TrimEnd('/')}/?go={Uri.EscapeDataString(go)}");
        });
        return app;
    }
}

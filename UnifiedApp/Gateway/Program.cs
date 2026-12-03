// The Gateway is the ONE public entry point (myapp.com in production, http://localhost:5100
// locally). It forwards each request to the right internal app based on the URL path. The apps
// behind it never need to know the public address.
using System.Net;
using Microsoft.AspNetCore.HttpOverrides;

var builder = WebApplication.CreateBuilder(args);

// Where to listen comes from configuration, not code:
//   appsettings.json             "Urls": "http://localhost:5100"   (local: this machine only)
//   appsettings.Production.json  "Urls": "http://0.0.0.0:5100"     (all interfaces, so the load
//                                                                   balancer can reach it)
//   To override both: the URLS environment variable or a --urls argument. ASPNETCORE_URLS does
//   NOT override them, because appsettings files take precedence over ASPNETCORE_* variables.
// Which Host names are accepted comes from "AllowedHosts" (host filtering is built in).

// TLS ends at Akamai or the load balancer, so requests arrive here as plain http from the load
// balancer's IP. Read the load balancer's X-Forwarded-* headers so that Request.Scheme becomes
// "https", Request.Host "myapp.com" and RemoteIpAddress the real client. YARP then passes those
// corrected values on to the apps in its own X-Forwarded-* headers. Without this step YARP would
// tell every app "http", because it replaces the incoming X-Forwarded-* headers by default.
//
// Only trusted proxies may set these headers, otherwise anyone could fake their IP or scheme.
// Loopback is always trusted (local testing); add your load balancer's IPs or subnets in
// configuration (ForwardedHeaders:KnownProxies / KnownNetworks).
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

    // How many proxies to walk back through in X-Forwarded-For. 1 = the load balancer only.
    // Akamai + load balancer = 2, but only if Akamai's IP ranges are trusted too.
    o.ForwardLimit = section.GetValue<int?>("ForwardLimit") ?? 1;

    // Only accept forwarded Host values we expect (same list as AllowedHosts).
    var allowed = builder.Configuration["AllowedHosts"];
    if (!string.IsNullOrEmpty(allowed) && allowed != "*")
        o.AllowedHosts = allowed.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
});

builder.Services
    .AddReverseProxy()
    .LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"));

var app = builder.Build();
app.UseForwardedHeaders();   // must run before the proxy so YARP sees the corrected values
app.MapReverseProxy();
app.Run();

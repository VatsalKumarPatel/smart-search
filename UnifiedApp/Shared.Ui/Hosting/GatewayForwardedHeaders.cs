using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.HttpOverrides;

namespace Shared.Ui.Hosting;

public static class GatewayForwardedHeaders
{
    // Every app sits behind the Gateway on the SAME server, so the X-Forwarded-* headers it sends
    // are trusted from loopback only (the ForwardedHeadersOptions default). After this,
    // Request.Scheme is "https", Request.Host is "myapp.com" and RemoteIpAddress is the real
    // client, so redirects, absolute links and login return URLs come out right.
    // Call it first, before UsePathBase and everything else.
    public static IApplicationBuilder UseGatewayForwardedHeaders(this IApplicationBuilder app) =>
        app.UseForwardedHeaders(new ForwardedHeadersOptions
        {
            ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost,
        });
}

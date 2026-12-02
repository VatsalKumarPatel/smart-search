using System.Text.Json;
using Microsoft.AspNetCore.Http.Features;

namespace CoreWeb.Realtime;

// Server-Sent Events for the whole shell.
//
//   GET  /sse/notifications  the stream (the shell opens exactly ONE per browser tab)
//   POST /sse/publish        demo only: push a notification to everyone
//   GET  /sse/stats          open connections on THIS server (handy during load tests)
//
// Every hop between the browser and this code (Akamai, the load balancer, the YARP gateway)
// closes a connection that stays silent for too long. YARP's default is 100 s; load balancers
// are often 60 s. The heartbeat below (a comment line every Sse:HeartbeatSeconds, default 15)
// keeps every hop busy, so it must stay SHORTER than the smallest idle timeout in the chain.
public static class SseEndpoints
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static IEndpointRouteBuilder MapSse(this IEndpointRouteBuilder app)
    {
        app.MapGet("/sse/notifications", StreamAsync);

        // Demo only. In production, publishing happens from your own server code (a command
        // handler, a background job, a queue consumer). It is not a public endpoint.
        app.MapPost("/sse/publish", (PublishRequest req, INotificationBus bus) =>
        {
            var title = (req.Title ?? "").Trim();
            if (title.Length is 0 or > 120) return Results.BadRequest("title is required (max 120 chars)");
            var body = (req.Body ?? "").Trim();
            if (body.Length > 500) return Results.BadRequest("body max 500 chars");
            var type = req.Type is "warn" or "info" ? req.Type : "info";
            return Results.Ok(bus.Publish(type, title, body));
        });

        app.MapGet("/sse/stats", (INotificationBus bus) =>
            Results.Json(new { server = Environment.MachineName, connections = bus.ConnectionCount, latestId = bus.LatestId }));

        return app;
    }

    public sealed record PublishRequest(string? Type, string? Title, string? Body);

    private static async Task StreamAsync(HttpContext ctx, INotificationBus bus, IConfiguration config,
        IHostApplicationLifetime lifetime)
    {
        // Stop when the browser goes away (YARP passes the disconnect through) OR when this
        // server is shutting down for a deploy. Ending the stream promptly lets EventSource
        // reconnect, through the load balancer, to a server that is still up.
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ctx.RequestAborted, lifetime.ApplicationStopping);
        var ct = stop.Token;
        var heartbeat = TimeSpan.FromSeconds(Math.Clamp(config.GetValue("Sse:HeartbeatSeconds", 15), 1, 300));

        var res = ctx.Response;
        res.ContentType = "text/event-stream";
        res.Headers.CacheControl = "no-cache, no-store";   // never let Akamai or a proxy cache it
        res.Headers["X-Accel-Buffering"] = "no";           // tells nginx-style proxies not to buffer
        ctx.Features.Get<IHttpResponseBodyFeature>()?.DisableBuffering();

        // Where to resume from: the browser sends Last-Event-ID automatically on reconnect.
        // A brand-new connection starts from "now" rather than replaying history.
        // Read the starting point BEFORE subscribing, then replay: anything published in
        // between is caught by the replay, and the id check below drops duplicates.
        long lastSent = TryParseLastEventId(ctx) ?? bus.LatestId;
        using var sub = bus.Subscribe();

        try
        {
            // retry: how long EventSource waits before reconnecting. The jitter matters: after
            // a server restarts, its thousands of users should not reconnect in the same second.
            await res.WriteAsync($"retry: {3000 + Random.Shared.Next(0, 5000)}\n\n", ct);

            foreach (var n in bus.Since(lastSent))
            {
                await WriteEventAsync(res, n, ct);
                lastSent = n.Id;
            }
            await res.Body.FlushAsync(ct);

            while (!ct.IsCancellationRequested)
            {
                bool hasData;
                using (var wait = CancellationTokenSource.CreateLinkedTokenSource(ct))
                {
                    wait.CancelAfter(heartbeat);
                    try
                    {
                        hasData = await sub.Reader.WaitToReadAsync(wait.Token);
                    }
                    catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                    {
                        // Nothing to send for `heartbeat` seconds: send a comment line. EventSource
                        // ignores it, but every proxy in the chain sees bytes and keeps the
                        // connection open.
                        await res.WriteAsync(": ping\n\n", ct);
                        await res.Body.FlushAsync(ct);
                        continue;
                    }
                }
                if (!hasData) break;   // the subscription was completed

                while (sub.Reader.TryRead(out var n))
                {
                    if (n.Id <= lastSent) continue;   // already sent during replay
                    await WriteEventAsync(res, n, ct);
                    lastSent = n.Id;
                }
                await res.Body.FlushAsync(ct);   // flush per batch: proxies forward it immediately
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // The client disconnected or the server is stopping. This is normal for SSE.
        }
    }

    private static Task WriteEventAsync(HttpResponse res, Notification n, CancellationToken ct) =>
        // JSON has no raw newlines, so it fits on a single `data:` line.
        res.WriteAsync($"id: {n.Id}\nevent: notification\ndata: {JsonSerializer.Serialize(n, Json)}\n\n", ct);

    private static long? TryParseLastEventId(HttpContext ctx)
    {
        var raw = ctx.Request.Headers["Last-Event-ID"].ToString();
        if (string.IsNullOrEmpty(raw)) raw = ctx.Request.Query["lastEventId"].ToString();
        return long.TryParse(raw, out var id) && id >= 0 ? id : null;
    }
}

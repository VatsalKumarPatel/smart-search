# Unified Health Platform — POC

Four separate, independently deployable ASP.NET Core MVC apps, presented to the user as
one product behind a single gateway. One solution, six projects. In-memory data (no DB).

## Projects

| Project    | Role                                                | Internal port |
|------------|-----------------------------------------------------|---------------|
| Gateway    | YARP reverse proxy — the ONLY public entry point    | 5100          |
| CoreWeb    | Serves the shell at `/` and the Home page           | 5001          |
| Clinical   | `/clinical` — Index, Patients (CRUD), Appointments  | 5002          |
| Billing    | `/billing`  — Index, Invoices (filter + live total) | 5003          |
| Medical    | `/medical`  — Index, Records                        | 5004          |
| Legacy     | `/legacy`   — stand-in legacy app, shown in an iframe | 5005        |
| Shared.Ui  | Razor Class Library: one `_Layout`, menu, css, js   | (library)     |

Users only ever visit **http://localhost:5100**.

## Run it (needs the .NET 8 SDK)

Six terminals from the solution folder:

    dotnet run --project CoreWeb
    dotnet run --project Clinical
    dotnet run --project Billing
    dotnet run --project Medical
    dotnet run --project Legacy
    dotnet run --project Gateway

Open **http://localhost:5100**. Open the browser console to watch each page's script
mount and unmount as you move around.

## What this POC demonstrates

**Multiple pages, each with its own JS, loaded only on that page**
- A partial declares its script:  `<section data-page-script="/clinical/js/pages/patient-list.js">`
- On every content swap the shell (see `Shared.Ui/wwwroot/js/app.js`, `activatePage`):
  1. calls the previous page's `unmount()` — removes its listeners (no leaks),
  2. dynamic-imports the new module — the browser caches it, so each file is fetched
     **only once** no matter how often you revisit (automatic de-duplication),
  3. calls the new module's `mount(root)`.
- Each page module exports `mount()` / `unmount()`:
  - `Clinical/wwwroot/js/pages/patient-list.js` — name filter + clears the add-form on save
  - `Billing/wwwroot/js/pages/billing-invoices.js` — status filter + live total
  - Medical pages carry **no** script — the loader just mounts nothing. Both work.

**In-memory CRUD (Patients)**
- `Clinical/Data/PatientStore.cs` is a static in-memory list (no database).
- List / Create / Edit / Delete are plain htmx calls that return small HTML fragments
  (`_PatientRow`, `_PatientEditRow`). These target table rows, **not** `#main-content`,
  so they do not create history entries or reload page JS.

**The single-app illusion (from the earlier steps, still holds)**
- One URL — the Gateway forwards by path (`Gateway/appsettings.json`).
- One look — shared `_Layout` in `Shared.Ui`.
- No reload / menu never flickers — htmx swaps only `#main-content`.
- No iframe — fragments go straight into the DOM.
- Frozen address bar — no `hx-push-url`; `pushState(state, "", location.href)`.
- Back / Forward still work — each entry carries a `{ screen }` note; `popstate` reloads it.
- Refresh / deep-link — `Views/_ViewStart.cshtml` checks `HX-Request`: htmx gets content
  only, a direct load gets the full shell.

**Live notifications over SSE (CoreWeb → Gateway → browser)**
- Stream: `GET /sse/notifications` in `CoreWeb/Realtime/SseEndpoints.cs`. It sends a heartbeat
  (`: ping`) every 15 s (`Sse:HeartbeatSeconds`), `retry:` with jitter, `id:` on every event so a
  reconnect replays what was missed (`Last-Event-ID`), no-cache headers, a flush per batch, and it
  stops when the browser disconnects or the server shuts down.
- The shell (`Shared.Ui/wwwroot/js/app.js`, Part 3) opens **one** EventSource per tab. It survives
  htmx swaps and re-broadcasts each message as an `app:sse` DOM event. Pages never open their own.
  The header pill shows the connection state and unread count, and messages pop up as toasts.
- Screen: **Live** (`/live`) lists notifications and lets you publish one to every open tab.
  `GET /sse/stats` shows open connections on this CoreWeb server.
- Gateway: `/sse/*` has its own route with `ActivityTimeout` 30 min (YARP's default of 100 s cuts
  quiet streams). The heartbeat is the real fix; the timeout is the safety margin.
- `InMemoryNotificationBus` works for **one** CoreWeb process. With several servers behind a load
  balancer, implement `INotificationBus` on a backplane (Redis, Postgres `LISTEN/NOTIFY`, SQL
  Server, a queue), so an event raised on server 1 reaches users connected to server 3.

**Legacy pages in an iframe (the `Legacy` project, port 5005, behind `/legacy`)**
- `CoreWeb /embed?src=/legacy/...` shows a legacy page in an iframe inside the normal shell. It's
  used by the **Legacy Orders** menu item, a link on Home and a link on the Billing page. `src`
  is checked against an allow-list (`EmbedController.AllowedPrefixes`).
- Same origin through the gateway, so the legacy app's `X-Frame-Options: SAMEORIGIN` and
  `frame-ancestors 'self'` still allow it, and cookies and anti-forgery tokens work as usual.
- `Legacy/wwwroot/js/legacy-embed.js` hides the legacy banner when framed and `postMessage`s its
  height (the iframe auto-sizes), its title, and `data-shell-nav` link clicks (opens a shell screen).
  The host side is `CoreWeb/wwwroot/js/pages/legacy-frame.js`.
- The legacy edit form posts back and then redirects using an **absolute URL built from the Host
  header**, like many old apps. The gateway's `legacy` route forwards the original host
  (`RequestHeaderOriginalHost`), so the redirect stays on `localhost:5100`.
- Known iframe trade-off: links clicked *inside* the iframe add browser history entries, so Back
  steps back inside the iframe first.

## Production: one public URL (e.g. myapp.com)

```
myapp.com → Akamai → load balancer → Gateway :5100 (each server) → apps on localhost:5001–5005
```

Only the **Gateway** gets the public address. The apps never need to know it: they listen on
`localhost` only and are reached through the Gateway on the same server. Every server runs
the same configuration.

**Gateway** (`Gateway/appsettings.Production.json`, loaded when `ASPNETCORE_ENVIRONMENT` is
Production, the default). Replace the marked values:
- `Urls`: `http://0.0.0.0:5100`, so the load balancer (another machine) can reach it.
  To override it, use the `URLS` environment variable or a `--urls` argument. `ASPNETCORE_URLS`
  does **not** override it, because appsettings files take precedence.
- `AllowedHosts`: `myapp.com`. Other Host headers get 400. If the load balancer's health probe,
  or the load balancer itself, sends a different Host (often the server's IP), add it too, or
  the probe fails.
- `ForwardedHeaders:KnownProxies` / `KnownNetworks`: your load balancer's IPs or subnets. Only
  they may set `X-Forwarded-For/Proto/Host`. The Gateway then sees `https`, `myapp.com` and the
  real client IP, and passes them on. YARP replaces incoming `X-Forwarded-*` headers, so
  without this every app would be told `http`.
- `ForwardLimit`: 1 = the client IP the load balancer reports. If it only reports Akamai's edge
  IP, trust Akamai's ranges and use 2.
- YARP's per-request logging is set to `Warning` (`Logging:LogLevel:Yarp`). At Information it
  costs more than the proxying itself.

**Apps:** CoreWeb, Clinical, Billing and Medical call `app.UseGatewayForwardedHeaders()`
(`Shared.Ui/Hosting`), which trusts `X-Forwarded-*` from loopback only, so `Request.Scheme`,
`Request.Host` and the client IP are the public ones. **Legacy** deliberately has no such
middleware, like a real old app: the Gateway forwards the original Host
(`RequestHeaderOriginalHost`), and its one absolute redirect reads `X-Forwarded-Proto` itself.

**Still needs the public URL written down elsewhere:** login (OIDC) redirect URIs, absolute
links in emails or PDFs, and the Akamai and load balancer host rules.

## The one thing to get right
Each module calls `app.UsePathBase("/clinical")` (etc.) so its routes line up behind the
gateway. This is the most common mistake in this kind of setup.

## Deliberately left out (add for production)
- Anti-forgery tokens on the CRUD POST/DELETE calls (wire htmx to send the token header).
- Shared login across the four apps (shared Data Protection key ring, or auth at the gateway).
- Publish `Shared.Ui` as a versioned NuGet package for true repo independence.
- Bundle htmx locally instead of the CDN for offline / locked-down environments.

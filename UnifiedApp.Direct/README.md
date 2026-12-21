# Unified Health Platform — direct (no gateway)

Same demo as `../UnifiedApp`, but **without the YARP gateway**. The old folder is untouched.

Every app is deployed on its own **subdomain** and the browser talks to each one directly:

| App       | Role                                         | Local address                       |
|-----------|----------------------------------------------|-------------------------------------|
| CoreWeb   | The **shell**: layout, nav, SSE, dashboard   | http://app.localtest.me:5001        |
| Clinical  | Patients CRUD fragments                      | http://clinical.localtest.me:5002   |
| Billing   | Invoice fragments                            | http://billing.localtest.me:5003    |
| Medical   | Records fragments                            | http://medical.localtest.me:5004    |
| Legacy    | Old app, shown in an iframe                  | http://legacy.localtest.me:5005     |
| Shared.Ui | Razor Class Library: layout, css, `app.js`, platform helpers | (library)       |

`*.localtest.me` resolves to 127.0.0.1, so there is nothing to add to a hosts file.
Users open only **http://app.localtest.me:5001**.

## Run it (.NET 8 SDK)

Five terminals from this folder:

    dotnet run --project CoreWeb
    dotnet run --project Clinical
    dotnet run --project Billing
    dotnet run --project Medical
    dotnet run --project Legacy

Any app can be stopped, redeployed or restarted without touching the others.

## What changed compared with the gateway version

| Concern | Gateway version | Direct version |
|---|---|---|
| Routing | YARP path rules | none: the browser calls each app's own URL |
| Module URLs | `/clinical/...` (`UsePathBase`) | `https://clinical.myapp.com/...` (app owns its root) |
| URLs in views | hard-coded `/clinical/createpatient` | `~/createpatient`, `app:billing/invoices` (tag helper makes them absolute) |
| Cross-origin | not needed (one origin) | CORS on every module, **only for the shell origin**, with credentials |
| Session | one origin | cookie on the parent domain (`Domain=.myapp.com`), validated in Redis by each app |
| Direct visit to a module URL | gateway returned the full shell | module redirects to `shell/?go=clinical/patients` |
| Legacy iframe | same origin, `X-Frame-Options: SAMEORIGIN` | own origin, CSP `frame-ancestors <shell>`; `postMessage` with exact origin checks |
| SSE | shell origin via gateway | unchanged: it's on the shell's own origin |
| Forwarded headers | gateway + loopback trust | each app trusts its load balancer (`ForwardedHeaders:*` config) |

## The pieces (all in `Shared.Ui`)

- **`Platform` config** (`appsettings.json` in every project): who am I (`Self`), where is the shell
  (`Shell`), where is each app (`Apps`). In production use environment variables, e.g.
  `Platform__Shell=https://app.myapp.com`, `Platform__Apps__clinical=https://clinical.myapp.com`.
- **`AddPlatform()` / `UsePlatform()`**: options, `IAppUrls`, forwarded headers, and the CORS policy
  (allowed origin = the shell only, credentials on, `HX-*` response headers exposed, preflight cached
  10 minutes). CORS runs before `UseStaticFiles`, because page scripts are `import()`ed cross-origin.
- **`AppUrlTagHelper`**: rewrites `hx-get/post/put/patch/delete` and `data-page-script`:
  - `~/path` is this app's own URL
  - `app:name/path` is another app's URL (`app:shell/...` for the shell)
  - anything else is left as written, so plain `/dashboard` still means "the shell".
  Server-side links also go through `IAppUrls.For("legacy", "/orders")`.
- **`UseShellOnly()`** (modules): browser navigation without `HX-Request` is redirected to the shell,
  which opens the screen via `?go=`. Adds `Vary: HX-Request`.
- **`app.js`** (shell): `htmx.config.withCredentials = true`; history, back/forward and the active
  menu item use absolute URLs; `?go=app/path` deep links resolve only to configured apps.

## Rules that keep this working (worth a CI check)

1. In a module view, never write `hx-get="/something"`, `fetch("/...")` or `src="/..."`.
   Use `~/...`, `app:name/...` or `IAppUrls`. A plain `/x` resolves against the **shell's** origin.
2. Page scripts that call their own module must build URLs from `import.meta.url`, not from `/`.
3. A module that adds a response header htmx needs must also list it in `HtmxResponseHeaders`.

## Production notes

- Put the shell and all apps under one registrable domain (`app.`, `clinical.`, ... `.myapp.com`) and
  scope the Redis-backed session cookie to `Domain=.myapp.com; Secure; HttpOnly; SameSite=Lax`.
  `Lax` is enough because the subdomains are the same *site*.
- Anti-forgery for the CRUD calls is still left out (as in the original). With Redis sessions, issue
  one CSRF token per session and send it as a header from an `htmx:configRequest` handler in `app.js`.
- Each app sets `AllowedHosts` and `ForwardedHeaders:KnownProxies/KnownNetworks` for its own load balancer.
- Common.UI/Shared.Ui is still a *library*: each app bundles the version it was built with. That keeps
  deployments independent. Publish it as a versioned NuGet package when the apps move to separate repos.
- Not run or compiled yet (the authoring environment had no .NET SDK): do `dotnet build` first.

# Harbor | UnifiedApp.Runtime

Can we update a shared grid, header or navigation once and still ship Billing independently? This working .NET 8 MVC example puts the shared UI in its own deployable host. Compare it with [UnifiedApp.Direct](../UnifiedApp.Direct), where CoreWeb hosts the layout and the apps reference Shared.Ui.

**Local demonstration only.** Use synthetic data. Each host has a separate in-memory store that resets on restart. There is no login, tenant boundary or durable database. Keep the listeners on localhost.

## Run the solution

Install the .NET 8 SDK and Node.js 22 with npm. From this directory run

```sh
npm ci
npm start
```

Wait for all five listening messages. Open [http://localhost:5310](http://localhost:5310) using the exact hostname. Ctrl+C stops the hosts. No reverse proxy, hosts-file entries, external CDN, Kendo subscription or database setup are required.

For Visual Studio, run `npm ci` and `npm run build` first. Open `UnifiedApp.Runtime.sln` to inspect the five projects. Use `node start.mjs` for the matching ports and working directories. To debug a single app, run the projects separately with `dotnet run --no-build --project Billing --urls http://localhost:5312` and equivalent commands from the table. Avoid running the group launcher and individual hosts at the same time.

| Project | Local port | Browser route | Responsibility |
| --- | ---: | --- | --- |
| Platform | 5310 | / and /work/runtime | MVC shell, lifecycle, activity, dashboard and grid |
| CoreApp | 5311 | /work/coreapp | Team and duty status |
| Billing | 5312 | /work/billing | Invoice amounts and payment status |
| Medical | 5313 | /work/medical | Record references and review state |
| Clinical | 5314 | /work/clinical | Visit references and scheduling state |

Each business project ships a template, a TypeScript page factory, a manifest, MVC API controllers and an SSE endpoint. Different ports create distinct origins locally. Production hostnames and authentication are outside this example.

## Present the demo

1. **Show the dashboard.** Start with the ₹12,000 seed balance. Open Overview in a second tab. In the first tab open Invoices, create a pending invoice for ₹500 and watch the second tab reach ₹12,500 without refreshing. Mark it Paid to return to ₹12,000. Delete it to restore the count.
2. **Explain concurrent edits.** Open the same invoice for editing in both tabs. Save the first, then save the second. The stale form receives a conflict. Close and reopen it to get the new revision.
3. **Show the shared UI.** Search Team, sort Records and filter Visits. Toggle Activity and use Back and Forward. Refresh a deep link. In DevTools Network, filter by `events` and point out the four direct connections. Internal navigation leaves the header and streams mounted.
4. **Check ownership.** Visit all four modules and then Runtime. Show one active page and four distinct module URLs. Counters measure lifecycle calls. Use heap snapshots for a memory test.
5. **Demonstrate a platform-only release.** Change the brand in `Platform/Views/Home/Index.cshtml` or the primary button styling in `Client/theme.css`. In a second terminal run `node build.mjs Platform`. CSS changes appear on a full refresh. Razor changes also require rebuilding and restarting Platform. The other four projects have no UI package to update.
6. **Demonstrate a Billing-only release.** Edit the heading in `Billing/view.html`, run `node build.mjs Billing`, then leave and re-enter Invoices. Only the Billing manifest and changed asset URL need to change. Restore your edit and rebuild the same target. The build leaves older hashed files available.
7. **Demonstrate failure recovery.** Block `http://localhost:5312/dist/manifest.json` in DevTools and navigate to Invoices. The platform shows a retry action. Other routes still work. Unblock the request and retry.

## Verify

`npm run build` performs strict TypeScript checking, esbuild compilation and a solution build. Run the optional browser test against a freshly started demo with no competing writes.

```sh
python -m pip install playwright
python -m playwright install chromium
python smoke.py
```

Set `CHROMIUM` to an installed Chromium executable if preferred. The test creates, searches, edits and deletes a row in every app, checks cross-tab sync and stale writes, navigates browser history, verifies the persistent header, exercises manifest failure and retry, and checks pagination, filtering and narrow-screen overflow.

## Implementation map

- [Architecture and adoption guide](ARCHITECTURE.md) explains tradeoffs, alternatives, measurement and rollout.
- [Shell](Client/shell.ts) resolves routes, imports remote pages and renders the dashboard.
- [Data and streams](Client/data.ts) manages service snapshots and direct SSE.
- [Shared grid](Client/grid.ts) owns the reusable CRUD interface. [Contracts](Client/contracts.ts) are type-only imports.
- [Billing](Billing/page.ts) provides a small independently built remote. [Demo backend](Services/Workspace.cs) is linked as source into four hosts to avoid duplicating CRUD scaffolding. The hosts share no runtime data.
- [Build](build.mjs) emits fingerprinted files into each host's own wwwroot. Generated assets are excluded from Git. Build assets **before** publishing a host, for example `node build.mjs Billing` followed by `dotnet publish Billing -c Release`.

The grid uses browser controls. This demo has no proprietary Kendo implementation or Kendo timing results. See the architecture guide for the integration and benchmarking plan.

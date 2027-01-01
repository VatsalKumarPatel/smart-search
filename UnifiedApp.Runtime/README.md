# Harbor | UnifiedApp.Runtime

Can we update a shared grid, header or navigation once and still ship Billing independently? This working .NET 8 MVC example puts the shared UI in its own deployable host. Compare it with [UnifiedApp.Direct](../UnifiedApp.Direct), where CoreWeb hosts the layout and the apps reference Shared.Ui.

**Local demonstration only.** Use synthetic data. Each host has a separate in-memory store that resets on restart. There is no login, tenant boundary or durable database. Keep the listeners on localhost.

**Platform owns the shared CRUD markup.** After the initial migration, deploy compatible changes to [`_CrudTable.cshtml`](Platform/Views/Shared/_CrudTable.cshtml) on Platform alone. Both unified and standalone apps pick up the new markup on the next document load. An open tab keeps its current template. The four business hosts no longer compile that Razor file.

## Run the solution

Install the .NET 8 SDK and Node.js 22 with npm. From this directory run

```sh
npm ci
npm start
```

Wait for all five listening messages. Open [http://localhost:5310](http://localhost:5310) using the exact hostname. Ctrl+C stops the hosts. No reverse proxy, hosts-file entries, external CDN, Kendo subscription or database setup are required.

## Standalone or unified

For a single app, run one of the commands below after `npm ci`. Each command builds its local UI and starts one MVC server. The four business hosts work with Platform stopped. To launch the full demo use `npm start` instead, or run the five commands in separate terminals. Use one launcher per port.

| Host | Start separately | Address | Pages |
| --- | --- | --- | --- |
| Platform | `npm run start:platform` | [5310](http://localhost:5310) | Combined overview, all twelve pages and Runtime |
| CoreApp | `npm run start:coreapp` | [5311](http://localhost:5311) | Team, Departments, Locations |
| Billing | `npm run start:billing` | [5312](http://localhost:5312) | Invoices, Payments, Refunds |
| Medical | `npm run start:medical` | [5313](http://localhost:5313) | Records, Prescriptions, Tests |
| Clinical | `npm run start:clinical` | [5314](http://localhost:5314) | Visits, Referrals, Tasks |

Standalone mode has its own overview, navigation and one SSE connection. The combined overview focuses on Team, Invoices, Records and Visits. The remaining eight collections load on navigation. Platform can start with a subset of services online, but needs the appropriate host for each remote page. Run all five for the complete dashboard. Launch profiles set the port for each project. For Visual Studio, run `npm run build` once before starting individual projects in `UnifiedApp.Runtime.sln`. Rebuild TypeScript after changes.

**Cross-check shared state.** Open [standalone Payments](http://localhost:5312/work/billing/payments) next to [unified Payments](http://localhost:5310/work/billing/payments). Create a payment on one side. Its status and amount appear on the other via the same Billing API and SSE cursor. Try editing from the other window. Payments, refunds and invoices are independent demonstration lists. Only invoices determine the dashboard balance.

The four business projects each serve a standalone Razor entry point plus three controller-rendered Razor partial views, a TypeScript page factory, MVC APIs and one SSE endpoint. Separate localhost ports simulate distinct origins. Production domain configuration and authentication remain outside this example.

## Verify direct links and JavaScript loading

1. Open the [combined dashboard](http://localhost:5310), then hover over Payments or copy its link. The link points to [Billing on 5312](http://localhost:5312/work/billing/payments). The same rule applies to dashboard cards, recent items, the sidebar and Runtime.
2. A normal click keeps SPA mode active. The address bar stays on the shell origin because the document and its header stay mounted. The history entry changes locally. In DevTools Network inspect the actual requests to 5312 for the manifest, controller HTML, page module, API and event stream. Try blocking requests to 5310 **after** the dashboard loads.
3. Select **Open apps directly** in the header to let a business link navigate to its own port. This loads a new document and its standalone navigation. Browser Back returns to the platform. Ctrl/Cmd-click or Open in new tab also follows the real URL. Leave the checkbox clear to reuse the current document.
4. Open all four apps in SPA mode and select **Runtime**. The script list shows four remote page modules plus a single shared controls bundle. Visiting a second page in the same app reuses its module and creates a fresh page instance.

| TypeScript class | Responsibility |
| --- | --- |
| [NavigationManager](Client/runtime/NavigationManager.ts) | Handles normal, direct and modified clicks, Back and Forward |
| [PageLoader](Client/runtime/PageLoader.ts) | Resolves the owning app manifest and loads its view and scripts concurrently |
| [ResourceManager](Client/runtime/ResourceManager.ts) | Shares pending imports, caches modules by full URL, tracks reuse and owns one controls runtime |
| [CrudTemplate](Client/runtime/CrudTemplate.ts) | Loads one shared table per document, validates it, then clones and binds each page |
| [ViewManager](Client/runtime/ViewManager.ts) | Fetches a Razor fragment directly and checks its page identifier before mounting |
| [LifecycleManager](Client/runtime/LifecycleManager.ts) | Cancels stale navigation and disposes the active instance before the next mount |

## MVC view ownership

[How one Razor partial powers 12 CRUD pages](CRUD-WALKTHROUGH.md) traces an invoice from its controller through `_CrudTable`, TypeScript initialization, a two-tab edit and widget disposal.

Both modes fetch the same HTML from the business controller. For example, loading [unified Refunds](http://localhost:5310/work/billing/refunds) or [standalone Refunds](http://localhost:5312/work/billing/refunds) requests [Billing's Razor fragment](http://localhost:5312/views/refunds). Inspect that last URL directly to see server-rendered HTML without the shell. Open the full page to interact with Kendo and CRUD.

| Project | Controller | Razor views | HTML routes |
| --- | --- | --- | --- |
| Platform | [HomeController](Platform/HomeController.cs) | [Index](Platform/Views/Home/Index.cshtml) | `/`, `/work/{module}/{page?}` |
| CoreApp | [CoreAppController](CoreApp/Controllers/CoreAppController.cs) | [Team, Departments, Locations](CoreApp/Views/CoreApp) | `/views/team`, `/views/departments`, `/views/locations` |
| Billing | [BillingController](Billing/Controllers/BillingController.cs) | [Invoices, Payments, Refunds](Billing/Views/Billing) | `/views/invoices`, `/views/payments`, `/views/refunds` |
| Medical | [MedicalController](Medical/Controllers/MedicalController.cs) | [Records, Prescriptions, Tests](Medical/Views/Medical) | `/views/records`, `/views/prescriptions`, `/views/tests` |
| Clinical | [ClinicalController](Clinical/Controllers/ClinicalController.cs) | [Visits, Referrals, Tasks](Clinical/Views/Clinical) | `/views/visits`, `/views/referrals`, `/views/tasks` |

Each action passes a typed [PageDefinition](Services/PageDefinition.cs) to its own view. The business view renders a heading, Add button and empty `data-crud-slot`. [Platform's controller](Platform/Controllers/ComponentsController.cs) serves [the shared table](http://localhost:5310/ui/v1/crud-table) separately. The browser binds the selected labels, status choices and amount input mode, then initializes Kendo and draws rows. No application server fetches another server's HTML.

## Prove a Platform-only change

1. Start the five hosts in separate terminals with the commands above. Open [unified Invoices](http://localhost:5310/work/billing) and [standalone Payments](http://localhost:5312/work/billing/payments). Check **Runtime → CRUD template** for **Platform**.
2. In `Platform/Views/Shared/_CrudTable.cshtml`, change the Actions heading to Row actions. Stop and restart **only** Platform with `npm run start:platform`. Keep all four business processes running. The group launcher stops all hosts together, so use separate terminals for this exercise.
3. Refresh both browser tabs. Both headings now read Row actions. Filter Network by `crud-table`. There is one template request per document and none per grid navigation. API calls and SSE still go directly to their owning apps.
4. Stop Platform again. Open a fresh tab on [standalone Team](http://localhost:5311/work/coreapp). Check **Runtime → CRUD template** for **Local fallback**. Try creating and editing a team member. The original bundled markup is available even without a prior successful visit. Restart Platform and reload to receive the latest shared UI.

The initial switch to a slot and loader needs one coordinated migration. Later compatible table markup updates are independent. A new control requiring different JavaScript, the frozen fallback itself, or the standalone shell's linked layout still has separate deployment requirements. See [the release matrix](ARCHITECTURE.md#runtime-table-release-matrix).

## Present the demo## Present the demo

1. **Show the dashboard.** Start with the ₹12,000 seed balance. Open Overview in a second tab. In the first tab open Invoices, create a pending invoice for ₹500 and watch the second tab reach ₹12,500 without refreshing. Mark it Paid to return to ₹12,000. Delete it to restore the count.
2. **Explain concurrent edits.** Open the same invoice for editing in both tabs. Save the first, then save the second. The stale form receives a conflict. Close and reopen it to get the new revision.
3. **Show the shared UI.** Search Team, sort Records and filter Visits. Toggle Activity and use Back and Forward. Refresh a deep link. In DevTools Network, filter by `events` and point out the four direct connections. Internal navigation leaves the header and streams mounted.
4. **Check ownership.** Visit all four modules and then Runtime. Show one active page and four distinct module URLs. Counters measure lifecycle calls. Use heap snapshots for a memory test.
5. **Demonstrate a platform-only release.** Follow [the heading change and outage exercise](#prove-a-platform-only-change).
6. **Demonstrate a Billing-only release.** Run the hosts in separate terminals. Edit the heading in `Billing/Views/Billing/Invoices.cshtml`, restart only Billing using `npm run start:billing`, then reopen Invoices with browser caching disabled. Razor compiles at build time. The shell and the other hosts keep running. Restarts reset Billing seed data.
7. **Demonstrate failure recovery.** Block `http://localhost:5312/dist/manifest.json` in DevTools and navigate to Invoices. The platform shows a retry action. Other routes still work. Unblock the request and retry.

## Verify

`npm run build` performs strict TypeScript checking, esbuild compilation and a solution build. Run the optional browser test against a freshly started demo with no competing writes.

```sh
python -m pip install playwright
python -m playwright install chromium
python smoke.py
```

Set `CHROMIUM` to an installed Chromium executable if preferred. The test creates, searches, edits and deletes a row on every one of the 12 pages, checks standalone-to-unified sync and stale writes, navigates browser history, verifies the persistent header, exercises manifest failure and retry, and checks pagination, filtering and narrow-screen overflow. It opens each standalone dashboard, visits all three pages, checks Kendo rendering, reloads a deep link with Platform unavailable and rejects unexpected cross-origin requests. The shared template is the one allowed cross-origin request for a standalone host.

For an automated release rehearsal, stop all demo servers after building, then run `python verify-platform-release.py`. This test launches the four business processes once, replaces only Platform with a temporary build containing a visible marker, and checks the marker in both modes. It also tests Billing with no Platform process. The temporary copy leaves the source views untouched.

## Implementation map

- [Architecture and adoption guide](ARCHITECTURE.md) explains tradeoffs, alternatives, measurement and rollout.
- [Shell](Client/shell.ts) resolves routes, imports remote pages and renders the dashboard.
- [Data and streams](Client/data.ts) manages service snapshots and direct SSE.
- [Shared grid](Client/grid.ts) owns the reusable CRUD interface. [Contracts](Client/contracts.ts) are type-only imports.
- [Billing](Billing/page.ts) provides a small independently built remote. [Demo backend](Services/Workspace.cs) is linked as source into four hosts to avoid duplicating CRUD scaffolding. The hosts share no runtime data.
- [Build](build.mjs) emits fingerprinted files into each host's own wwwroot. Generated assets are excluded from Git. Build assets **before** publishing a host, for example `node build.mjs Billing` followed by `dotnet publish Billing -c Release`.

## Kendo UI Core and TypeScript

[Controls](Client/controls.ts) initializes real **Kendo UI Core** widgets. The shared grid uses a Kendo Button for Add and a DropDownList for filtering. Forms use TextBox, DropDownList and NumericTextBox for monetary amounts. Data rows, search, sorting and pagination use our own HTML table implementation. The commercial Telerik Grid is outside this demo.

The ResourceManager dynamically imports [Grid](Client/grid.ts) on first CRUD navigation from a matching copy on the business host. If its fingerprint differs, the shell supplies the pinned build instead. Its Kendo and jQuery JavaScript dependencies load once per document. The Kendo theme is included with the initial CSS. A modal owns its own widget scope and destroys it on close. A page destroys its remaining controls on navigation.

Each project's `page.ts` is a typed factory. Its `pages.json` supplies field labels, status options and monetary validation shared between frontend and server. The four servers use the same [MVC scaffolding](Services/Workspace.cs), with a separate store and concurrency revisions per collection. For example, Billing exposes `/api/invoices`, `/api/payments` and `/api/refunds`. The old single-list `/api/items` route has been replaced.

Use [Kendo UI Core](https://github.com/telerik/kendo-ui-core) with the pinned npm dependencies. No CDN calls, license key or proprietary JS files are needed. Generated assets stay out of Git.

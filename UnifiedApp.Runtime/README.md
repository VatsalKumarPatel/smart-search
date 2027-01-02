# Harbor | UnifiedApp.Runtime

[Three-minute presenter guide (PDF)](EHR-Demo-Explained.pdf) explains the prior demo in plain language. Its timing example predates the progressive startup changes; see the current performance guide below.

Can we update a shared grid, header or navigation once and still ship Billing independently? This working .NET 8 MVC example puts the shared UI in its own deployable host. Compare it with [UnifiedApp.Direct](../UnifiedApp.Direct), where CoreWeb hosts the layout and the apps reference Shared.Ui.

**Synthetic data only.** Each host resets on restart. Anyone can choose an Administrator persona in this local sandbox. There is no real login or durable database. Keep it on localhost and never use patient data.

[Partner configuration, permissions and field dictionary](EHR-GUIDE.md) covers the demo scenarios, implementation diagrams, adding a page, the 1,000-action fixture and production gaps.

**One Platform release updates all five online experiences.** After the one-time migration, publish compatible changes to the header, navigation, sidebar, layout, theme, CRUD template, shared JavaScript or Kendo controls on Platform alone. Refresh the browser to pick up the release. A standalone app can also start with Platform stopped, using a generated snapshot of its last local build.

[See the startup and release diagrams](ARCHITECTURE.md#how-the-shared-shell-starts) and [run the release rehearsal](#prove-a-platform-only-change).

[Browser architecture and worker diagrams](BROWSER-CACHE.md) explain cross-tab display preferences and the cache for hashed JS and CSS. Try Compact rows and Striped rows under Page settings. Permissions and patient data stay out of the service worker.

[Performance benchmarks and failure isolation](PERFORMANCE.md) documents startup, deferred Kendo loading, warm-up and recovery.

## Run the solution

Install the .NET 8 SDK and Node.js 22 with npm. From this directory run

```sh
npm ci
npm start
```

Wait for all five listening messages. For a warmed Release build use `npm run start:optimized` and wait for the five warm-up messages. Open [http://localhost:5310](http://localhost:5310) using the exact hostname. Ctrl+C stops the hosts. No reverse proxy, hosts-file entries, external CDN, Kendo subscription or database setup are required.

## Try the EHR scenario

1. Open **Medical → Records** as Hospital / Administrator. Add a record with an insurance reference. Switch to Clinic and observe the Membership ID and Review date fields. Switch back to Hospital.
2. Open **Page settings**, select **Medical / Records**, and change the label for text1. Turn on Required, remove Create from Nurse, then save. The change applies only to Hospital on Medical. A second clean tab reloads through SSE.
3. Choose Nurse and revisit Records. Check that Add has disappeared. Switch to Receptionist and verify that the detail column and Prescriptions link are absent. Changing profiles resets the document to Overview.
4. Use **Clinical → Handoff** to demonstrate an independent Razor screen. It consumes the same policy resolver and layout.

## Standalone or unified

For a single app, run one of the commands below after `npm ci`. Each command builds its local UI and starts one MVC server. The four business hosts work with Platform stopped. To launch the full demo use `npm start` instead, or run the five commands in separate terminals. Use one launcher per port.

| Host | Start separately | Address | Pages |
| --- | --- | --- | --- |
| Platform | `npm run start:platform` | [5310](http://localhost:5310) | Combined overview, 12 CRUD pages, Handoff, settings and Runtime |
| CoreApp | `npm run start:coreapp` | [5311](http://localhost:5311) | Team, Departments, Locations |
| Billing | `npm run start:billing` | [5312](http://localhost:5312) | Invoices, Payments, Refunds |
| Medical | `npm run start:medical` | [5313](http://localhost:5313) | Records, Prescriptions, Tests |
| Clinical | `npm run start:clinical` | [5314](http://localhost:5314) | Visits, Referrals, Tasks, Handoff |

Standalone mode has its own overview, navigation and one SSE connection. The combined overview focuses on Team, Invoices, Records and Visits. The remaining eight collections load on navigation. Platform can start with a subset of services online, but needs the appropriate host for each remote page. Run all five for the complete dashboard. Launch profiles set the port for each project. For Visual Studio, run `npm run build` once before starting individual projects in `UnifiedApp.Runtime.sln`. Rebuild TypeScript after changes.

**Cross-check shared state.** Open [standalone Payments](http://localhost:5312/work/billing/payments) next to [unified Payments](http://localhost:5310/work/billing/payments). Create a payment on one side. Its status and amount appear on the other via the same Billing API and SSE cursor. Try editing from the other window. Payments, refunds and invoices are independent demonstration lists. Only invoices determine the dashboard balance.

All four applications share one header, navbar, activity sidebar, settings editor, layout and Kendo runtime. Each has three CRUD actions. Clinical also has [Handoff](http://localhost:5314/work/clinical/handoff), a Razor checklist without a grid or page script. Each app returns its own permitted menu, MVC views, APIs and SSE stream. Separate localhost ports simulate distinct origins.

## Verify direct links and JavaScript loading

1. Open the [combined dashboard](http://localhost:5310), then hover over Payments or copy its link. The link points to [Billing on 5312](http://localhost:5312/work/billing/payments). The same rule applies to dashboard cards, recent items, the sidebar and Runtime.
2. A normal click keeps SPA mode active. The address bar stays on the shell origin because the document and its header stay mounted. The history entry changes locally. In DevTools Network inspect the actual requests to 5312 for the manifest, controller HTML, page context, API and event stream. Try blocking requests to 5310 **after** the dashboard loads.
3. Select **Open apps directly** in the header to let a business link navigate to its own port. This loads a new document and its standalone navigation. Browser Back returns to the platform. Ctrl/Cmd-click or Open in new tab also follows the real URL. Leave the checkbox clear to reuse the current document.
4. Visit Records and Tasks, then select **Runtime**. You should see two optional script URLs and a shared controls bundle. Billing uses only the shared behavior. The build discovers optional scripts by action name.

| TypeScript class | Responsibility |
| --- | --- |
| [ShellLoader](Client/bootstrap.ts) | Selects one Platform release or its local fallback before starting the workspace |
| [NavigationManager](Client/runtime/NavigationManager.ts) | Handles normal, direct and modified clicks, Back and Forward |
| [PageLoader](Client/runtime/PageLoader.ts) | Resolves the owning app manifest and loads its view and scripts concurrently |
| [ResourceManager](Client/runtime/ResourceManager.ts) | Shares pending imports, caches modules by full URL, tracks reuse and owns one controls runtime |
| [CrudTemplate](Client/runtime/CrudTemplate.ts) | Loads one shared table per document, validates it, then clones and binds each page |
| [ViewManager](Client/runtime/ViewManager.ts) | Fetches a Razor fragment directly and checks its page identifier before mounting |
| [LifecycleManager](Client/runtime/LifecycleManager.ts) | Cancels stale navigation and disposes the active instance before the next mount |

## MVC view ownership

[How one Razor partial powers 12 CRUD pages](CRUD-WALKTHROUGH.md) traces an invoice from its controller through `_CrudTable`, TypeScript initialization, a two-tab edit and widget disposal.

Both modes fetch the same HTML from the business controller. For example, loading [unified Refunds](http://localhost:5310/work/billing/refunds) or [standalone Refunds](http://localhost:5312/work/billing/refunds) requests [Billing's Razor fragment](http://localhost:5312/views/refunds). Inspect the fragment response in DevTools. A bare URL has no session token and receives HTTP 401. Open the full page to interact with Kendo and CRUD.

| Project | Controller | Razor views | HTML routes |
| --- | --- | --- | --- |
| Platform | [HomeController](Platform/HomeController.cs) | [Index](Platform/Views/Home/Index.cshtml) | `/`, `/work/{module}/{page?}` |
| CoreApp | [CoreAppController](CoreApp/Controllers/CoreAppController.cs) | [Team, Departments, Locations](CoreApp/Views/CoreApp) | `/views/team`, `/views/departments`, `/views/locations` |
| Billing | [BillingController](Billing/Controllers/BillingController.cs) | [Invoices, Payments, Refunds](Billing/Views/Billing) | `/views/invoices`, `/views/payments`, `/views/refunds` |
| Medical | [MedicalController](Medical/Controllers/MedicalController.cs) | [Records, Prescriptions, Tests](Medical/Views/Medical) | `/views/records`, `/views/prescriptions`, `/views/tests` |
| Clinical | [ClinicalController](Clinical/Controllers/ClinicalController.cs) | [Visits, Referrals, Tasks, Handoff](Clinical/Views/Clinical) | `/views/visits`, `/views/referrals`, `/views/tasks`, `/views/handoff` |

Each MVC action passes a typed [PageDefinition](Services/PageDefinition.cs) to its own view. The view supplies the business heading and caption. [ViewManager](Client/runtime/ViewManager.ts) inserts them into the common [page frame](Client/layout/page.html). [Platform's controller](Platform/Controllers/ComponentsController.cs) serves [the table](http://localhost:5310/ui/v1/crud-table) separately. The shell binds labels and statuses before initializing Kendo. No application server forwards business requests.

## Prove a Platform-only change

1. Use the five individual launch commands above so restarting Platform does not stop the business servers. Open [unified Invoices](http://localhost:5310/work/billing) and [standalone Payments](http://localhost:5312/work/billing/payments). In both tabs, **Runtime** shows the source of the shell and CRUD template, plus the loaded JavaScript URLs.
2. Change Harbor in [header.html](Client/layout/header.html), the Live activity heading in [right-sidebar.html](Client/layout/right-sidebar.html), or the dashboard title in [shell.ts](Client/shell.ts). Stop and restart **only** Platform with `npm run start:platform`. This builds Platform's assets without writing any business application's output.
3. Refresh both tabs. The new UI appears in both. Inspect Network for the Platform release descriptor, fingerprinted shell module (including the table markup), and theme. Navigation among business pages reuses the document and continues to call each business host directly.
4. Stop Platform. Open [standalone Team](http://localhost:5311/work/coreapp) in a fresh browser tab. Runtime shows **Local fallback**. Local navigation, Kendo, CRUD and SSE remain available. Restart Platform and refresh to receive the online release again.

The four hosts share the source for the minimal entry document and launch protocol. Separate deployable copies of the generated fallback are needed for a first visit with Platform down. An old offline copy will not gain a new design until that host is republished. See the [release matrix](ARCHITECTURE.md#runtime-table-release-matrix).

## Present the demo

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

Set `CHROMIUM` to an installed Chromium executable if preferred. The test creates, searches, edits and deletes a row on every one of the 12 pages, checks standalone-to-unified sync and stale writes, navigates browser history, verifies the persistent header, exercises manifest failure and retry, and checks pagination, filtering and narrow-screen overflow. It opens each standalone dashboard, visits all three pages, checks Kendo rendering, reloads a deep link with Platform unavailable and rejects unexpected cross-origin requests. Standalone documents allow the Platform manifest, common script and stylesheet. Business traffic stays local.

For an automated release rehearsal, stop all demo servers after building, then run `python verify-platform-release.py`. This test launches the four business processes once, replaces only Platform with a temporary build containing a visible marker, and checks the marker in both modes. It also tests all four business apps with no Platform process. The temporary copy leaves the source views untouched.

Run `python verify-cache.py` against a fresh demo to check display-cache hits and invalidation. For the policy suite, restart the five hosts and run `python verify-ehr.py`. The suite changes in-memory settings. Run `python verify-scale.py` after building to generate a temporary CoreApp on 5391. See [test boundaries](EHR-GUIDE.md#verification).

## Implementation map

- [Architecture and adoption guide](ARCHITECTURE.md) explains tradeoffs, alternatives, measurement and rollout.
- [Shell](Client/shell.ts) resolves routes, imports remote pages and renders the dashboard.
- [Data and streams](Client/data.ts) manages service snapshots and direct SSE.
- [Shared grid](Client/grid.ts) owns the reusable CRUD interface. [Contracts](Client/contracts.ts) are type-only imports.
- [Action discovery](Services/PageDefinition.cs), [policy resolver](Services/Policy.cs) and [shared MVC backend](Services/Workspace.cs) are compiled into each business host. [Settings](Client/settings.ts) and [profile selection](Client/profile.ts) ship in the Platform shell.
- [Build](build.mjs) emits fingerprinted files into each host's own wwwroot. Generated assets are excluded from Git. Build assets **before** publishing a host, for example `node build.mjs Billing` followed by `dotnet publish Billing -c Release`.

## Kendo UI Core and TypeScript

[Controls](Client/controls.ts) initializes real **Kendo UI Core** widgets. The shared grid uses a Kendo Button for Add and a DropDownList for filtering. Forms use TextBox, DropDownList and NumericTextBox for monetary amounts. Data rows, search, sorting and pagination use our own HTML table implementation. The commercial Telerik Grid is outside this demo.

The ResourceManager dynamically imports [Grid](Client/grid.ts) on first CRUD navigation from a matching copy on the business host. When the fingerprint differs, the manager fetches the new controls from the origin of the selected shell module, including in standalone mode. Its Kendo and jQuery JavaScript dependencies load once per document. The shell uses lightweight workspace CSS; the selected Kendo widget stylesheet loads with the first grid. Editor code loads on first Add or Edit. A modal owns its own widget scope and destroys it on close. A page destroys its remaining controls on navigation.

[BillingController](Billing/Controllers/BillingController.cs) demonstrates defaults declared once on MVC actions. Partner-specific labels, permissions, validators and display rules arrive through the authorized page context. The four hosts share the same implementation with separate stores and revisions.

Use [Kendo UI Core](https://github.com/telerik/kendo-ui-core) with the pinned npm dependencies. No CDN calls, license key or proprietary JS files are needed. Generated assets stay out of Git.

# Decision guide for the MVC platform pilot

## Proposal for engineering leadership

Approve a pilot with one platform owner and one feature team. Use Billing as the first consumer. Demonstrate a shared UI release without rebuilding business apps, an independent Billing rollback, and a repeatable performance comparison before migrating other teams. Keep an ordinary full-page link available for each unmigrated screen.

The cost of moving shared UI out of NuGet is a wider failure impact. A platform defect can reach every team simultaneously. Contract tests, staged rollout, retained releases and a rollback rehearsal are part of the investment. Measure release coordination hours alongside browser performance.

## What changes and why

| Current problem or hypothesis | Proposed change | Evidence to collect |
| --- | --- | --- |
| Common Razor UI copied into each release through a shared package | Serve the shell centrally and mirror its pinned controls asset | Count consuming app rebuilds for a theme change |
| Synchronous Kendo loading delays parsing of HTML | Remove inline dependencies where migrated, schedule scripts in order | Compare HTML parse stalls, first paint and main-thread work |
| Full navigation creates a fresh JS context | Replace the business outlet, retain the document | Count document loads and library evaluations |
| Kendo wrappers resize after hydration | Reserve space using final theme dimensions | Inspect layout shift sources and CLS |
| Hidden tabs and dialogs initialize eagerly | Create controls on first use and dispose on close | Compare initial CPU with first interaction latency |
| Page-specific IIFEs can outlive the DOM through listeners | Explicit page factories and disposal ownership | Compare retained objects after repeated transitions |
| Independent servers need live updates | One browser-owned stream per service in each tab | Inspect streams, reconnects, latency and connection counts |
| Cross-app deployment dependency | Versioned artifacts and an explicit interface | Exercise compatible upgrade, incompatible manifest and rollback |

## Request flow

```mermaid
sequenceDiagram
    participant B as Browser
    participant P as Platform MVC
    participant A as Billing MVC
    participant M as Medical MVC
    B->>P: GET /work/billing
    P-->>B: Shell with hashed runtime and theme
    B->>P: GET /ui/v1/crud-table once
    P-->>B: Shared Razor template
    B->>A: Open /events and GET /api/invoices
    B->>M: Open /events and GET /api/records
    B->>A: Revalidate manifest
    par Template
        B->>A: GET /views/invoices from BillingController
    and Behavior
        B->>A: Import hashed ES module
    end
    B->>B: Create and mount shared grid
    B->>A: PUT invoice with revision
    A-->>B: Saved item or conflict
    A-->>B: SSE cursor when state changes
    B->>A: Refresh snapshot if cursor changed
    B->>B: Navigate, dispose grid and retain shell
    B->>M: Load medical manifest, Razor view and module
```

CoreApp and Clinical follow the same pattern. The browser handles navigation under the platform origin. A full reload requests the shell again. Each app owns its assets and endpoints. There is no request forwarding by Platform. A streaming-aware proxy is viable elsewhere, but this pilot deliberately leaves it out.

The sample uses fixed route and origin mappings. A new business route requires a shell change today. For larger estates, keep an approved registry of origins and let each publish menu definitions and supported routes. Match route prefixes to the owning origin and reject collisions. Resolve module-relative URLs against that origin. Never accept an executable URL from user input.

## Which requests reach port 5310?

A physical URL, a browser history entry and a network request are different things. Every business link includes its owning origin. In unified mode NavigationManager intercepts only registered destinations and updates the path using same-origin history. PageLoader requests the manifest and Razor fragment on the business host. ResourceManager imports that host's JavaScript. API reads, writes and streams go directly to the same service. Opening the URL in a new tab uses the business host's MVC document. Switching the address bar between ports necessarily creates a new document, so that mode trades away persistent widgets and stream reuse.

The build emits the same fingerprinted grid and Kendo bundle on each host. The shell embeds the expected path. The first compatible remote supplies that bundle, and all later pages share the same promise. During a mixed release a different or missing fingerprint makes the shell use its own pinned asset. The shell is still required for initial unified entry, full refresh, and that version fallback. If the matching remote cannot serve its advertised file the page exposes Retry. Never publish a manifest before its assets are available.

The browser test blocks 5310 after bootstrap, then visits all twelve business pages, checks the four original streams and counts network requests for controls and application scripts. This verifies request routing on matching builds. It does not measure production throughput or prove a particular server was overloaded.

## Build and release boundaries

- esbuild compiles TypeScript before deployment. The browser sees only JavaScript. Strict `tsc` checks are a separate step because transpilation alone does not validate types.
- The feature teams import the Platform interface as a type. No component code is copied into a business bundle. In separate repositories, publish declarations as a private npm package. Keep backend DTOs and stable C# utilities in NuGet when useful.
- New manifests use version 4 for the slot. The loader also accepts version 3 business views containing the previous complete table. The loader checks it and validates asset paths. Business manifests revalidate on entry. A new URL can load a new module in an existing document. The shell stays on its initial release until reload.
- Publish hashed assets first and switch manifests last. Keep old assets through the session and rollback window. Publish new versions to a small cohort, run consumer tests, observe error rates, then promote. Roll back by switching to the last good manifest. Breaking changes need concurrent contract support or coordinated migration. Periodically refresh long-running documents to bound the number of imported releases.
- Static assets may use a CDN. Keep credentials, tenant configuration, antiforgery values and personalized markup out of immutable templates. The shell and API responses use no-store. A service worker is optional. Measure ordinary HTTP caching first.

## MVC rendering and cache boundaries

[How one Razor partial powers 12 CRUD pages](CRUD-WALKTHROUGH.md) traces an invoice from its controller through `_CrudTable`, TypeScript initialization, a two-tab edit and widget disposal.

The entry controller returns the full Razor document on initial navigation or deep-link refresh. Each feature controller has three named actions returning typed partial views. The browser resolves the selected view through the service manifest and validates the expected route and page key before mounting. HTML, the app-specific module and the shared grid chunk load in parallel. The grid enhances the existing Razor markup and fills the table body from the API snapshot.

Only the hashed JavaScript and CSS use immutable caching. MVC fragments contain no records, tokens or user-specific markup and are private-cacheable for 60 seconds in the demo. Replace that policy with no-store when introducing user-specific content. Keep markup compatible through the cache window or change the contract and route together. Only Platform compiles the shared table. It sends no-store markup once at document startup. Each new page clones the in-memory prototype. A feature-specific view update requires only its owning MVC host.

## Runtime table release matrix

| Change | Deploy | When it becomes visible |
| --- | --- | --- |
| Compatible table markup, explanatory text or heading | Platform only | New documents and refreshes in both modes |
| Page heading or business-specific view | Its MVC application | After the fragment cache expires or is cleared |
| Updated offline snapshot | Rebuild the hosts that need the new embedded copy | New documents using fallback |
| New widget behavior or a breaking DOM contract | Stage a compatible loader and controls first, then the template | After compatible consumers deploy and reload |
| Shared outer layout and shell assets | Platform for unified mode, rebuild standalone copies to update their own shell | Next document load |

**Release order.** Publish the v1 endpoint and upgraded platform loader first. Allow old tabs to refresh before deploying slot-based business views and their v4 manifests together. A v3 view with its full table still works in the new loader. Once migrated, keep the v1 hooks stable. Roll back a compatible markup change by restoring the previous Platform artifact. For a breaking change, retain v1 while migrating to a separate versioned endpoint.

**Availability.** The browser requests `http://localhost:5310/ui/v1/crud-table` immediately and shares a single promise. Home and Runtime can render independently. A CRUD page waits for the result alongside its other assets. A failure, timeout after 2.5 seconds, redirect, invalid response type, unexpected markup or incompatible version selects the embedded [v1 snapshot](Client/runtime/crud-v1.fallback.html) for this document. A reload tries Platform again. A cold unified entry still needs the Platform server. A standalone entry does not. The offline snapshot intentionally remains stable until separately refreshed and tested.

**Trust boundary.** The four allowed localhost origins make a credential-free GET. Platform receives no business rows or configuration. The template is trusted UI code, and the selector checks only detect compatibility problems. They do not sanitize arbitrary HTML. In deployment use an approved HTTPS origin, restrict CORS and CSP to trusted sources and keep sensitive data out of the template. The demo endpoint and origin list are local development settings.

## Ownership, state and failure modes

The document owns the header, sidebar, activity feed, dashboard snapshots and EventSources. The current page owns its root, event handlers, dialog and mutations. Abort the previous navigation before fetching another page. Dynamic imports cannot be aborted, so check the navigation signal before mounting. Closing a page aborts client requests. A server may already have applied a mutation, so reconcile using its current state.

Classes clarify ownership. They cannot force garbage collection. Keep the imported module free of mutable page state. Dispose timers, subscriptions, observers and third-party widgets before removing their nodes. A weak reference registry alone cannot release objects captured by global listeners. A production nested component tree should dispose children first, unregister namespaced jQuery events and clean up popup DOM outside the outlet.

Each SSE stream carries three collection cursors, one per page. The demo checks the revision every second and sends periodic heartbeats. A changed cursor triggers a snapshot reload. The epoch changes on process restart. The activity feed is a bounded sync log, not an audit trail. Failed streams reconnect through EventSource. Last-known rows can remain visible while disconnected. Each new tab opens four more streams. Test real connection capacity, idle timeouts, HTTP protocol and reconnect bursts. A SharedWorker can potentially share subscriptions among compatible same-origin tabs after partitioning by user and tenant. It cannot initialize DOM-dependent controls for the page.

Unified mode reads four primary collections for the dashboard and refreshes a secondary collection on entry. Standalone mode reads its own three lists. At scale use summary endpoints, server paging and page-scoped detail queries. Replace polling with application change notifications and a durable event strategy where missed updates matter. Use durable storage with atomic concurrency tokens across hosts. Current records are synthetic and process-local. Restarts reset item revisions, so reload any open forms after a restart.

## Standalone deployment tradeoff

The outer document still has a build-time fallback for independent operation. Each business project links the same Razor view and HomeController source, and the asset builder emits a local copy of the shell and its lazy chunks. The server marks the host in the Razor document. That value limits standalone navigation, data requests and SSE to the current origin. Unified mode never downloads those fallback shells. It imports only the selected remote's own factory and view, sharing a single Kendo runtime across all applications. The diagnostic count tracks four factory URLs, even though there are twelve pages.

The standalone shell keeps working independently. This layout copy is separate from the runtime table template, which online standalone hosts also receive from Platform. In a multi-repository rollout, version a standalone bootstrap artifact or allow a platform-hosted fallback when offline independence is unnecessary. Keep a prior release until all clients support the new contract. Contract 4 maps collection keys to MVC view routes and passes the selected key to the factory.

## Kendo UI Core today and commercial migration plan

The pilot uses Kendo UI Core Button, TextBox, NumericTextBox and DropDownList. All API calls go to MVC directly. The first CRUD page loads the lazy shared controls bundle. Kendo dependencies can still be substantial. Measure that first visit separately from subsequent navigation. The hosts enable compression for static assets only, leaving SSE outside the compression pipeline. The shared table is custom. To pilot a licensed Kendo Grid follow these steps.

1. Inventory exact jQuery, Kendo, MVC adapter, theme, localization and licensing requirements. Keep the existing Tag Helpers on legacy pages until each flow has parity tests. Adding defer to Kendo alone can break inline initialization.
2. Use the licensed library once in the shell in the correct dependency order. Begin with the full bundle for compatibility. Compare vendor-supported modular builds after capturing coverage across editing, exports, popups and rarely used features. Avoid overlapping dependencies.
3. Replace the implementation behind `createGrid` with a typed adapter. Initialize only inside the supplied element, use unique widget identifiers, preserve transport serialization and server paging, and destroy the widget exactly once on disposal. Abort pending transports and detach external handlers.
4. Verify editing, model binding, validation, keyboard navigation, accessibility, localization, permissions, export and tenant-specific columns. Extend the simple demo contract for these use cases before rollout.
5. Match skeleton dimensions to the actual theme. The sample has a route placeholder and reserved table area. It does not prove zero layout shift. Workers may prepare data, but cannot share a compiled Kendo instance with the document.

## Trust and operational gates

All modules imported into this document have the shell's privileges. Use only trusted release pipelines. Treat remote HTML as executable-risk content even when it has no script tags. Isolate untrusted applications in a separate document. Do not rely on a class boundary, the manifest check or CORS for authorization.

Before using real data, require HTTPS, authenticated sessions, API-level authorization and tenant validation, restricted origins, a reviewed CSP and antiforgery protection for cookie-authenticated writes. Validate identity and access on streams too. Native EventSource does not take arbitrary bearer headers. Test the actual SSO and cookie policies across production domains. Clear snapshots and close streams on logout or tenant switch. Disable any persistent cache for private data. This local demo implements none of the identity workflow.

## Measurement and rollout

Run the existing page and the pilot on the same machine, browser, data volume and throttling profile. Record cold load, warm reload, internal navigation and first use of a hidden control separately. Repeat each at least ten times and retain traces. Compare medians and tail cases. Record HTML generation time, transferred bytes, compile/evaluate time, long tasks, widget initialization, FCP, LCP, CLS, and click-to-ready using custom marks. Document-level metrics alone miss internal navigation.

Cycle Team → Invoices → Records → Visits → Overview 50 times. After warm-up and garbage collection compare heap snapshots, detached nodes, listeners and retained widget instances. Verify one active page and four streams per tab. Simulate a missing manifest, an unsupported contract, slow responses, rapid clicks and a failed deployment. Verify the other routes remain usable and the prior version can be restored.

Proceed from a pilot to a second application only after parity, isolation, rollback and performance checks pass. No Kendo speedup, production capacity, memory plateau or deployment savings have been measured by this repository's smoke test.

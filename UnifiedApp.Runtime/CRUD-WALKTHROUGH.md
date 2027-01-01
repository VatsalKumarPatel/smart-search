# How one Razor partial powers 12 CRUD pages

**Each page has its own MVC action and Razor view. All twelve use the same two-field form and table design.** The page definition changes the labels, status options and input type. The selected service determines which records the user sees and edits. The shared TypeScript Grid connects those two things.

For a quick demonstration, open [Invoices](http://localhost:5310/work/billing), then [Payments](http://localhost:5310/work/billing/payments). Notice that the amount field stays numeric while the reference label, statuses and records change. Then open [Team](http://localhost:5310/work/coreapp). The second field is now a text role. See [setup instructions](README.md#run-the-solution) to start the hosts.

## 1. What is actually shared?

There are three distinct kinds of reuse. They have different deployment and memory implications.

| What is reused | When | What remains separate |
| --- | --- | --- |
| [`_CrudTable.cshtml`](Platform/Views/Shared/_CrudTable.cshtml) markup | Only Platform compiles it. The central shell fetches it once at startup. | Every page gets a new clone with its own field labels and statuses. |
| [Grid](Client/grid.ts) and [Kendo controls](Client/controls.ts) JavaScript | The document loads a shared controls bundle on first use | Each page gets a new Grid instance, its own handlers, filter state and widget references. |
| [Workspace and ItemsController](Services/Workspace.cs) source | The business projects compile the same C# scaffolding | Each running host has its own catalog. Each collection has a separate dictionary, lock, ID sequence and revision counter. |

```mermaid
flowchart TD
    A["Local bootstrap"] --> X{"Platform shell ready?"}
    X -->|No| E
    X -->|Yes| B["Fetch Platform template once"]
    B --> C{"Compatible response in time?"}
    C -->|Yes| D["Platform Razor markup"]
    C -->|No| E["Bundled v1 fallback"]
    D --> F["One prototype per document"]
    E --> F
    F --> G["Clone and bind field definitions"]
    H["MVC heading in shared page frame"] --> G
    G --> I["Mount Kendo widgets and draw API rows"]
```

**Deployment consequence.** [Platform's controller](Platform/Controllers/ComponentsController.cs) owns the shared template. [Billing](Billing/Billing.csproj) and the other business projects have no project link to `_CrudTable.cshtml`. For compatible markup changes, deploy Platform alone. Both modes pick up the new template on the next document load. An already open document keeps its current version. See the [release exercise](README.md#prove-a-platform-only-change).

**What happens without Platform?** An independent business host serves its own entry document, assets, views and data. [CrudTemplate](Client/runtime/CrudTemplate.ts) falls back to a snapshot generated from the same partial at build time if the endpoint fails or takes longer than 2.5 seconds. This also works on a first visit. Runtime identifies the source. When the shell itself falls back, it uses the snapshot immediately. It may look older until a refresh reaches Platform or the snapshot itself is updated.

## 2. Trace one invoice page from the controller to the browser

The full document and the business fragment are different responses. On a refresh, [HomeController](Platform/HomeController.cs) returns [Index.cshtml](Platform/Views/Home/Index.cshtml) with a local [bootstrap](Client/bootstrap.ts). It chooses the release as shown in the [startup diagram](ARCHITECTURE.md#how-the-shared-shell-starts). The selected [shell](Client/shell.ts) mounts the header, navigation, main outlet, activity panel and shared dialog. During normal SPA navigation that document stays mounted.

| URL | What to look for |
| --- | --- |
| [Unified Invoices](http://localhost:5310/work/billing) | The platform document hosts the Billing page. |
| [Standalone Invoices](http://localhost:5312/work/billing) | Billing serves both the document and its business resources. |
| [Billing manifest](http://localhost:5312/dist/manifest.json) | The page module URL, controls fingerprint and view routes for all three Billing pages. |
| [Invoice HTML](http://localhost:5312/views/invoices) | The heading, Add action and an empty slot for the table. |
| [Platform table](http://localhost:5310/ui/v1/crud-table) | Filters, table structure, pager and inert form template without business data. |
| [Invoice data](http://localhost:5312/api/invoices) | A cursor and rows are returned as JSON. |

### The server selects and renders the view

At startup, [DemoHost](Services/Workspace.cs) reads [Billing/pages.json](Billing/pages.json) into [PageDefinition](Services/PageDefinition.cs) objects keyed by collection. [Billing/Program.cs](Billing/Program.cs) provides the seed rows. The action in [BillingController](Billing/Controllers/BillingController.cs) selects the invoice definition.

```csharp
[HttpGet("invoices")]
public IActionResult Invoices() => PartialView(pages["invoices"]);
```

The controller route adds `/views`. MVC uses the action name to find [Views/Billing/Invoices.cshtml](Billing/Views/Billing/Invoices.cshtml). The view returns a caption and a heading.

```cshtml
<small>Billing / Invoices</small>
<h1 data-page="@Model.Key">@Model.Title</h1>
```

[ViewManager](Client/runtime/ViewManager.ts) checks that the heading identifies invoices and inserts it into the [shared page frame](Client/layout/page.html). This frame supplies the section, Add button and empty `data-crud-slot`. Changing the frame is a Platform release.

The [template loader](Client/runtime/CrudTemplate.ts) checks the v1 version marker, table controls, form hooks and absence of script elements. It clones the validated template, fills the labels using text content, creates option elements and configures the detail input. It replaces the slot before Kendo initialization. A new clone keeps the previous page's statuses, filter values and widget wrappers out of the next page.

### The browser selects the code and data

```mermaid
sequenceDiagram
    participant S as Shell
    participant L as PageLoader
    participant B as Billing 5312
    participant P as Platform 5310
    S->>P: GET /ui/v1/crud-table at startup
    P-->>S: Generic markup stored in memory
    S->>S: Click Invoices
    S->>S: Dispose previous page and update history
    S->>L: Load Billing with key invoices
    L->>B: GET /dist/manifest.json
    B-->>L: Contract 5 and resource paths
    par Razor markup
        L->>B: GET /views/invoices
        B-->>L: Caption and heading
    and App module
        L->>B: Import Billing module on cache miss
    and Controls
        L->>B: Import matching controls on first use
    end
    L->>L: Bind cloned template and create Grid
    L-->>S: Page with mount and dispose methods
    S->>S: Insert fragment and mount controls
    S->>S: Show rows or waiting state
```

This diagram assumes matching builds and Billing as the first business page. The data request runs independently. Unified mode starts primary snapshots, including invoices, on application startup. Secondary pages such as Payments refresh on entry. If data arrives first, the grid draws immediately. Otherwise the waiting message remains until a sync event triggers a redraw.

| Class | Work performed on that click |
| --- | --- |
| [NavigationManager](Client/runtime/NavigationManager.ts) | Matches the real Billing link. Normal clicks update local history. Direct mode or opening a new tab follows the business port. |
| [LifecycleManager](Client/runtime/LifecycleManager.ts) | Aborts the previous navigation, disposes the current page and mounts only the current result. |
| [PageLoader](Client/runtime/PageLoader.ts) | Resolves the manifest, waits for the template alongside the three resource operations and injects a grid factory bound to the selected root and service. |
| [ViewManager](Client/runtime/ViewManager.ts) | Checks the expected path, parses HTML off-screen and checks the page key and absence of script tags. Use only trusted hosts. |
| [ResourceManager](Client/runtime/ResourceManager.ts) | Shares pending and completed imports by URL. The first matching remote supplies the controls. A fingerprint mismatch uses the shell's pinned copy. |
| [CrudTemplate](Client/runtime/CrudTemplate.ts) | Shares one request and supplies a fresh, bound clone to each page. |
| [Shared page factory](Client/page.ts) | Selects the matching options from the bundled JSON and calls `platform.createGrid(options)`. |

The MVC server and TypeScript bundle consume the same JSON at different times. Deploy configuration and generated assets together. An outdated bundle can otherwise initialize widgets using options different from those rendered by Razor.

## 3. The contract between Razor and TypeScript

| Markup | Produced by | Browser behavior |
| --- | --- | --- |
| `[data-grid]`, `data-page`, `#new` | Shared frame and business heading | ViewManager copies the page key to the root. Grid handles Add and Controls enhances the button. |
| Search and status filter | Shared partial | Search uses a native input. Kendo DropDownList raises the filter change callback. Both reset the page index. |
| `#sort`, `tbody`, `.pages` | Shared partial | Grid sorts the filtered list, takes five rows, renders escaped cell values and updates Previous and Next. |
| `[data-wait]`, `#retry` | Shared partial | A failed or pending snapshot can be fetched again without reloading the shell. |
| `template[data-editor]` | Shared partial | The inert form is cloned when Add, Edit or Delete is clicked. |
| `dialog` | Shell view | Hosts the cloned form. A separate Controls instance owns its widgets. |

The **table is a custom HTML table**. The demo uses Kendo UI Core Button, DropDownList, TextBox and NumericTextBox. The class named `Grid` is the project's TypeScript class. Search, sorting and paging happen in the browser over the collection snapshot.

### How the same model produces different screens

| Host | Collection | Name column | Detail column | Status choices |
| --- | --- | --- | --- | --- |
| CoreApp | [Team](CoreApp/Views/CoreApp/Team.cshtml) | Full name | Role | On duty, Off duty, On leave |
| CoreApp | [Departments](CoreApp/Views/CoreApp/Departments.cshtml) | Department | Lead | Open, Limited, Closed |
| CoreApp | [Locations](CoreApp/Views/CoreApp/Locations.cshtml) | Site name | City | Active, Opening, Inactive |
| Billing | [Invoices](Billing/Views/Billing/Invoices.cshtml) | Invoice number | Amount (₹) | Pending, Paid, Overdue |
| Billing | [Payments](Billing/Views/Billing/Payments.cshtml) | Payment reference | Amount (₹) | Received, Processing, Failed |
| Billing | [Refunds](Billing/Views/Billing/Refunds.cshtml) | Refund reference | Amount (₹) | Requested, Approved, Sent |
| Medical | [Records](Medical/Views/Medical/Records.cshtml) | Record reference | Document type | In review, Filed, Draft |
| Medical | [Prescriptions](Medical/Views/Medical/Prescriptions.cshtml) | Prescription reference | Pharmacy | Draft, Issued, Archived |
| Medical | [Tests](Medical/Views/Medical/Tests.cshtml) | Test reference | Laboratory | Ordered, In progress, Reported |
| Clinical | [Visits](Clinical/Views/Clinical/Visits.cshtml) | Visit reference | Department | Scheduled, Completed, Cancelled |
| Clinical | [Referrals](Clinical/Views/Clinical/Referrals.cshtml) | Referral reference | Specialty | Sent, Accepted, Closed |
| Clinical | [Tasks](Clinical/Views/Clinical/Tasks.cshtml) | Task | Owner | Open, In progress, Done |

All three Billing screens use a numeric editor. The server independently validates that the amount is positive and has at most two decimal places. Other pages use text. The generic store saves `detail` as a string even for amounts. Payments and refunds do not settle invoices automatically. Only invoice rows affect the dashboard's outstanding balance.

## 4. Follow a write through both tabs

Open [unified Payments](http://localhost:5310/work/billing/payments) and [standalone Payments](http://localhost:5312/work/billing/payments). Both call the same Billing process. No business write passes through port 5310.

| Operation | Request to Billing | Result |
| --- | --- | --- |
| Create | `POST /api/payments` with name, detail and status | 201 with the created row |
| Read | `GET /api/payments` | 200 with rows and cursor. Filtering uses this snapshot. |
| Read one | `GET /api/payments/{id}` | 200 or 404. The edit dialog normally uses the existing row. |
| Update | `PUT /api/payments/{id}` with fields and the original revision | 200 on success, 409 on a stale revision |
| Delete | `DELETE /api/payments/{id}?revision={revision}` | 204 on success, 409 on a stale revision |

```mermaid
sequenceDiagram
    participant A as Unified tab
    participant B as Billing API
    participant W as Payments workspace
    participant T as Standalone tab
    A->>B: Save edited payment with revision 1
    B->>W: Check current revision under lock
    alt Row still at revision 1
        W->>W: Save and advance collection revision
        W-->>B: Updated row
        B-->>A: 200 OK
        A->>B: Refresh snapshot
        B-->>T: SSE cursor changes
        T->>B: GET /api/payments
        B-->>T: New snapshot
        T->>T: Redraw visible rows
    else Another edit already won
        B-->>A: 409 Conflict
        A->>A: Keep dialog open and show conflict
    end
```

**Two different checks protect the flow.** A row revision detects a stale edit or deletion. A collection cursor combines a process epoch and revision to tell clients when to refresh. Editing another row advances the collection cursor without invalidating the original row's revision.

The [Application and Service classes](Client/data.ts) keep one EventSource per business host per document. Billing sends a map of three collection cursors. The server checks for changes once per second. The event carries no payment rows. An active subscriber fetches a new snapshot when the cursor differs. The writer also refreshes immediately, so event timing can affect the order of requests.

Try editing the same payment in both tabs before saving either. Save tab A, then submit the older form in tab B. The table can refresh behind the open form while the form retains its original revision. Close and reopen the rejected edit to see the new values. A deleted row returns 404. Invalid data returns 400.

## 5. What survives when the user leaves?

```mermaid
flowchart TD
    N["Navigate from Invoices to Payments"] --> A["Abort previous navigation"]
    A --> D["Dispose invoice Grid"]
    D --> E["Remove sync listener and cancel pending writes"]
    D --> K["Destroy grid and editor widgets"]
    D --> H["Clear handlers and dialog content"]
    E --> R["Replace outlet and mount Payments"]
    K --> R
    H --> R
    P["Retained shell, module cache and Billing stream"] --> R
```

The shared module contains reusable code. The instance contains page-specific state. Returning to Invoices creates a new instance with fresh filter and paging state. The document can retain service snapshots and imported modules. Runtime counters verify calls to mount and dispose. Heap snapshots are needed to prove that objects are collectible.

| Resource | Lifetime or cache rule |
| --- | --- |
| Platform table | One credential-free, no-store request per document. The prototype stays in memory until reload. |
| Business Razor fragment | Private browser cache for 60 seconds in this demo. Keep personalized data out of this cached response. |
| Business manifest | Revalidated on page entry. |
| Fingerprinted scripts and CSS | Immutable HTTP assets. The current document also reuses its imported modules. |
| Editor widgets | Destroyed on dialog close or page disposal. |
| Page widgets and handlers | Disposed when the page changes. |
| Service snapshots and SSE | Managed by the document. Streams close on page hide and reconnect on a restored document. |

## 6. When should a feature stop using this partial?

Use the current partial for a list with one name, one detail, one status and the same CRUD lifecycle. For example, changing the Team role label belongs in [CoreApp/pages.json](CoreApp/pages.json). A Billing-specific banner belongs in [Invoices.cshtml](Billing/Views/Billing/Invoices.cshtml). A common pagination change touches the shared partial and [Grid.draw](Client/grid.ts).

A real invoice with line items, taxes, discounts and totals needs its own Razor editor, typed request model, server validation and TypeScript page class. Keep navigation, resource loading and disposal. Extend the loader's current grid-specific root check and factory contract before introducing a non-grid page. The existing implementation also assumes a single active grid and one dialog. Multiple simultaneous grids would need unique IDs or scoped selectors and separate dialog ownership.

## 7. Five-minute verification during a presentation

1. Compare the business fragment, Platform table and JSON links in section 2. Find the heading in the first response, the empty `tbody` and form in the second, and the actual rows in the third. Show the combined result in Elements.
2. Open DevTools Network and navigate from Invoices to Payments. Filter by `5312`. Show the new MVC route and collection request. A warm cache may satisfy the HTML request locally.
3. Visit Runtime. Point out that three Billing pages share one page module and the document uses one controls bundle. The number of page instances changes as you navigate.
4. Demonstrate the two-tab revision conflict from section 4. Explain why SSE delivers cursors and why the server still checks each write.
5. Review [smoke.py](smoke.py) for the automated checks and [the architecture guide](ARCHITECTURE.md) for rollout, trust boundaries and profiling.

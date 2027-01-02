# Partner-aware MVC workspaces

Use the [setup and demo script](README.md) and [browser caching guide](BROWSER-CACHE.md) alongside this guide. All examples use fictional data. In each business app the same shell renders the header, navigation, profile bar, main outlet, dialog and activity rail. Differences in available links and controls come from the current session.

**This is a local sandbox.** Anyone can choose any sample persona, including Administrator. The session endpoint demonstrates server-side checks for an issued profile. It does not verify a person's identity, membership or care relationship. Never expose these hosts to real EHR data. The existing database and identity provider are outside this repository.

## Demonstrate the difference

Start with Hospital / Administrator / P001. Open [Records](http://localhost:5310/work/medical) and the [Medical app](http://localhost:5313/work/medical) side by side. Both sessions address the same Medical process. Create a synthetic record. Change patient in the second tab and revisit Records. The original write is absent because Medical partitions records by patient. Both patients get identical demo seeds initially.

| Default | Hospital | Clinic | Diagnostics |
| --- | --- | --- | --- |
| Additional text | Insurance reference | Membership ID | Specimen ID |
| List field | Coverage | Hidden | Priority |
| Date field | Hidden | Review date | Review date |
| Deletion allowed by partner | Yes | No | No |
| Rows per page | 5 | 3 | 3 |
| Row styling | Standard | Compact and striped | Striped |
| Refunds | Enabled | Enabled | Disabled |

Open [Page settings](http://localhost:5310/work/settings). Select Medical / Records. Rename the insurance field, make it required, set a shorter length and change Nurse access. Save and return to Records. The second clean tab reloads after its next stream update. A draft editor freezes and offers a reload instead of submitting against changed rules. Use dummy text when testing this. There is no durable draft store.

To test a disabled page, select Diagnostics and open Billing / Refunds in settings. An administrator can edit disabled page settings even though the page is absent from navigation. Re-enable it to restore access. Restarting the owning process resets both settings and records.

## One controller action defines one route

```mermaid
flowchart TD
    A["MVC action and WorkspacePage"] --> B["Discover action name and defaults"]
    B --> C["Apply partner and role"]
    C --> D{"Permitted and enabled?"}
    D -->|No| E["Omit link and reject access"]
    D -->|Yes| F["Publish menu entry"]
    F --> G{"Page type"}
    G -->|Razor only| H["Render typed fragment"]
    G -->|CRUD| I["Load context and Razor"]
    I --> J["Bind grid and optional script"]
```

The shell lists four approved host origins. It has no hand-written page list. [PageDefinition.Discover](Services/PageDefinition.cs) finds attributed actions on workspace controllers. The same attribute supplies the MVC GET route and business defaults. No manual page JSON, page-specific switch in the shell or registration in another application is required. Generated manifests still exist for asset fingerprints.

| Pattern | Example | What the developer writes |
| --- | --- | --- |
| Standard CRUD | [Invoices](Billing/Controllers/BillingController.cs) | Attribute, action and typed heading fragment |
| Page class | [Records](Medical/Scripts/Records.ts) | An optional class and factory for extra UI with its own lifecycle |
| Adapted IIFE | [Tasks](Clinical/Scripts/Tasks.ts) | An explicit start function with cleanup for a legacy module |
| Razor only | [Handoff](Clinical/Views/Clinical/Handoff.cshtml) | A typed checklist rendered on the server with no grid or page module |

### Add a page to Medical

1. Add this action inside [MedicalController](Medical/Controllers/MedicalController.cs).

   ```csharp
   [WorkspacePage("scan", "Scan reference", "Facility", "Ordered", "Reviewed")]
   public IActionResult Scans() => Render();
   ```

2. Create `Medical/Views/Medical/Scans.cshtml` in the same format as [Tests](Medical/Views/Medical/Tests.cshtml).

   ```cshtml
   @model PageDefinition
   <small>Medical / Scans</small>
   <h1 data-page="@Model.Key">@Model.Title</h1>
   ```

3. Restart only Medical. Without seed rows the list starts empty. Refresh the unified shell to discover the route. The browser uses `/work/medical/scans`, `/views/scans`, `/api/scans/context` and `/api/scans`. The primary page per host omits the final segment on its work URL.
4. Add `Medical/Scripts/Scans.ts` only if you need behavior beyond the grid. Follow the Records factory signature. Run `npm run start:medical` to bundle new scripts and start that host. [build.mjs](build.mjs) discovers top-level TypeScript files with alphanumeric action names. A script is requested only on navigation to its page. Keep action keys unique per host.
5. Review the seeded role matrix and partner defaults before enabling new screens. Use `RazorOnly = true` for server-rendered pages like Handoff. They use View and Enabled. Standard CRUD controls, mutations and display density do not apply to those pages.

The default store is deliberately generic. A prescription order, encounter note or multi-line invoice needs domain validation, a dedicated model and its own endpoint. Reuse the shell and add a suitable lifecycle adapter for custom interactive screens. The Handoff path only renders Razor. A legacy module needs explicit cleanup before it can be mounted safely.

## Resolve policy and enforce it twice

```mermaid
flowchart TD
    A["Issued persona"] --> R["PageContextResolver"]
    P["Partner settings"] --> R
    S["Security matrix"] --> R
    F["Field dictionary"] --> R
    R --> G{"Enabled and view granted?"}
    G -->|No| X["403"]
    G -->|Yes| V["Permitted page context"]
    V --> U["Render fields and actions"]
    V --> D["Project readable data"]
    U --> W["Submit mutation"]
    W --> K{"Latest rights and versions valid?"}
    K -->|Yes| T["Validate fields and commit"]
    K -->|No| Z["Reject without mutation"]
```

[Policy.cs](Services/Policy.cs) contains the sandbox session issuer, policy defaults, administration API and resolver. Each host issues its own opaque bearer token with a two-hour lifetime. [Application](Client/data.ts) keeps it in the current document and sends it only to that host. The demo stores synthetic picker values in tab session storage. Cross-origin demo links transfer these picker values in a fragment and remove it on entry. Never put real patient identifiers or credentials in selectors, storage or links like these. A production system should derive an authorized encounter context on the server.

| Role | Initial access |
| --- | --- |
| Administrator | All enabled pages, policy administration and CRUD subject to the partner delete switch |
| Physician and Nurse | View non-billing pages and create or edit Medical and Clinical records |
| Receptionist | View non-billing pages except Prescriptions, with the detail field hidden |
| Billing | View CoreApp and Billing and write Billing entries |
| Auditor | View enabled pages with read-only detail |

1. The server resolves partner, role and patient from the issued token. [ContextFilter](Services/PageDefinition.cs) protects the business fragment and collection routes. The menu is only a convenience. Missing tokens return 401 and inaccessible pages return 403. Settings require Administrator.
2. The partner-level Enabled switch and View permission gate every page. Create requires writable detail. Delete requires both the role grant and partner switch. A hidden detail is projected as null, its label is omitted from the rendered controls and updates must omit the field. A read-only detail is preserved on edits. Reference and status are standard fields.
3. Supplemental dictionary visibility is partner-wide. Role-level field permission in this pilot covers the standard detail field. The server returns visible supplemental fields, rejects unknown or hidden submissions and retains hidden values during updates. It checks required values, lengths, valid calendar dates, dropdown membership, permitted statuses and positive monetary amounts. Role-specific permissions for every supplemental field would need additional policy definitions.
4. The server checks the current policy while holding a partner/page lock before writing. A stale configuration version or row revision returns 409. A revoked action returns 403. A malformed field returns 400. API responses and MVC fragments use no-store. A role or patient change starts a new document, dropping current component state.
5. Medical and Clinical partition stores by partner, patient and page. CoreApp and Billing partition by partner and page only. This is synthetic scoping. It does not implement patient-level billing authorization.

## Map to existing configuration tables

| Existing source | Demo equivalent | Production adapter responsibility |
| --- | --- | --- |
| Security matrix | Settings.SecurityMatrix | Resolve verified role membership, user overrides, record scope and explicit denies |
| partner_configs | Settings.PartnerConfigs | Map approved page switches, display options and workflow constraints to typed values |
| Partner data dictionary | Settings.DataDictionary | Translate logical codes to approved column bindings and safe lookup lists |
| Existing Text1, DDL1 and Date1 columns | Entry.Fields | Read and write allowed physical columns inside the owning service |

The example uses logical `text1`, `ddl1` and `date1` keys and fixed field kinds with seeded lookup choices. The admin can change labels, order, visibility, required state and text length. The server refuses a hidden required field. Store adapters can map more slots without exposing SQL identifiers to clients. Validate existing records before tightening constraints. Here a changed rule applies on the next write and does not backfill old records.

## Invalidation and deployment

```mermaid
sequenceDiagram
    participant A as Administrator
    participant M as Medical MVC
    participant C as Policy cache
    participant B as Open browser
    A->>M: PUT settings with version
    M->>M: Check admin and validate
    M->>C: Replace policy and clear role projections
    M-->>A: New version
    M-->>B: SSE visible versions and cursors
    alt Clean document
        B->>M: Reload and obtain fresh context
    else Unsaved editor
        B->>B: Disable submit and prompt for reload
    end
    B->>M: Later write with version and revision
    M->>M: Recheck current permissions
```

Each process holds policy per partner/page and caches derived results by role. Request context is reused by the controller and view. A save increments the version, rotates the display key and clears derived results. The SSE reader checks visible page keys and versions. Policy changes refresh the document to rebuild navigation. Record changes trigger scoped data refreshes. A dirty editor may still contain previously delivered values until discarded. A real clinical system needs a revocation-specific screen lock and authorized draft recovery.

For multiple replicas, persist configuration and revisions in the existing database. Use a transaction and reliable change publication, invalidate application memory and any Valkey keys by scope, and test missed events and reconnects. Replace the one-second per-connection cursor scan with a change feed before targeting high concurrency. Keep patient values outside shared metadata caches. The demo includes no Redis, Valkey or database dependency.

## Verification

Use separate fresh hosts for suites that change settings. See [README](README.md) for prerequisites.

| Command | What it exercises |
| --- | --- |
| `python smoke.py` | Twelve CRUD flows, controls, direct requests, stale edits, navigation and standalone fallback |
| `python verify-ehr.py` | Role denials, patient and partner isolation, dictionary validation, live settings, dirty forms and Razor-only navigation |
| `python verify-cache.py` | Display cache reuse, asset caching, invalidation and worker-disabled startup |
| `python verify-platform-release.py` | Stop the demo servers first. Replace only Platform while the four business processes keep running |
| `python verify-scale.py` | Generate 1,000 MVC actions in a temporary CoreApp using one fixture view. Open three selected pages on 5391 |

The scale test checks discovery and lazy loading. It does not test 1,000 unique complex views, simultaneous users, production latency or memory stability over a clinical shift. The menu still transfers all authorized entries and caps visible results at 25 per host with search. The server still resolves permissions and emits cursors for the entire permitted set. Profile realistic roles and data volumes before deciding on server-side search, menu paging and stream subscriptions.

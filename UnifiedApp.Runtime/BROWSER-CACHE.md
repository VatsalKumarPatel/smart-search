# Browser caching for the EHR demo

Start with **which decision may be stale**. A missed row-density setting can safely fall back to standard spacing. An old access grant, patient response or validation rule can change what a person sees or saves. Those decisions stay on the owning host.

## Proposed browser architecture and implemented paths

```mermaid
flowchart TD
    A["Open workspace tab"] --> B["Local bootstrap"]
    B --> C{"Request type"}
    C -->|Hashed JS or CSS| D["Service worker"]
    D --> E{"Cache Storage hit?"}
    E -->|Yes| F["Return immutable asset"]
    E -->|No| G["HTTP cache or approved host"]
    G --> H["Verify response and store copy"]
    C -->|Business page| I["Authorized MVC and context"]
    I --> J["Current display key"]
    J --> K{"Document memory hit?"}
    K -->|Yes| L["Apply row styles"]
    K -->|No| M{"Worker memory hit?"}
    M -->|Yes| L
    M -->|No| N["GET display from owner"]
    N --> O["Copy two booleans to memory"]
    O --> L
    C -->|SSE and writes| P["Direct owning service"]
    P -->|Policy change| I
```

[Bootstrap](Client/bootstrap.ts) registers the same compiled [service worker](Client/worker/worker.ts) on each document origin. [DisplayCache](Client/runtime/DisplayCache.ts) manages the short-lived document map and worker messages. [PageLoader](Client/runtime/PageLoader.ts) requests the current context every time, then looks up the optional styling in parallel with control loading. [Application](Client/data.ts) reads direct streams. No worker forwards business calls to Platform.

### Why one worker per origin

A tab on port 5310 and another tab on port 5310 can reuse an active worker. A tab opened directly on 5313 has its own registration and storage even if the user selects the same profile. The worker controlling 5310 can handle an eligible CORS script imported by its tab from 5313. It cannot take control of the tab at 5313. Browser storage partitioning may further limit reuse.

```mermaid
flowchart TD
    A["Unified tab A"] --> W["Worker on 5310"]
    B["Unified tab B"] --> W
    W --> C["Public assets on 5310 storage"]
    W --> D["Volatile display flags"]
    E["Medical tab on 5313"] --> X["Worker on 5313"]
    X --> Y["Separate public assets and flags"]
    A --> M["Medical MVC and SSE"]
    B --> M
    E --> M
```

The application uses a service worker because it can handle static requests and messages. A SharedWorker could coordinate live in-memory work across compatible tabs of the same origin, but adding it here would create another lifecycle without removing the asset worker. Neither option shares a DOM, mounted Kendo widgets or page instances. SSE connections remain per tab and owning host.

## Cache contract

| Content | Where | Lifetime and invalidation |
| --- | --- | --- |
| Compact and striped row booleans | Current document and active worker memory | Up to 60 seconds per lookup entry, 256 keys per map. Each settings save creates a different random key. |
| Fingerprinted bootstrap, shell, grid, optional page scripts and theme | Normal HTTP cache plus Cache Storage | Immutable URL per build. Worker retains at most 64 asset entries after cleanup. A new hash selects a new response. |
| Worker program | Browser registration | Root script served with no-cache. Registration uses updateViaCache none. |
| Shell and module manifests | Network or HTTP revalidation | Keep mutable release pointers out of worker storage. |
| Generic table | Parsed prototype in the document | Refresh to load the current release. |
| Security matrix, enablement, page context, field rules, session and Razor responses | Authorized calls to the business service | No persistent worker storage. Current rendered UI and JS use effective values while mounted. |
| Patient data and live updates | Current application state | No-store responses. No worker cache, background replay or offline mutation queue. |

The flags map stores only a random key, two booleans and an expiry time. Expiry is checked on lookup. Entries can disappear earlier if the browser stops the worker. An already mounted page does not poll when its entry expires. The SSE policy version triggers refresh. A fresh context supplies a new key even if the change notification was missed. Restarting a host regenerates the keys.

```mermaid
sequenceDiagram
    participant A as Tab A
    participant W as Worker memory
    participant M as Medical MVC
    participant B as Tab B
    A->>M: Request Records context
    M-->>A: Authorized settings and key K1
    A->>W: Query K1
    W-->>A: Miss
    A->>M: Request display flags
    M-->>A: K1 and two booleans
    A->>W: Store K1
    B->>M: Request Records context
    M-->>B: Authorized settings and key K1
    B->>W: Query K1
    W-->>B: Return flags
    M-->>B: SSE policy version changed
    B->>M: Reload and request context
    M-->>B: New key K2
    B->>W: Query K2
    W-->>B: Miss
```

A worker reply has a 100 ms budget. A miss uses the authorized display endpoint with a 1.5 s timeout. A key mismatch, timeout or failed display request falls back to standard spacing. If no worker controls the page, the local map and ordinary HTTP cache still work. The first visit may happen before registration finishes. Repeated display requests are possible when two cold tabs race or the worker has stopped.

**Cost tradeoff.** Separating two small flags introduces a cold request after the context. This demo makes worker reuse measurable. For two booleans alone, including them directly in the required context will often be simpler and faster. Use this cache pattern for larger, independently reused, non-sensitive preferences after measuring. Hashed files already benefit from immutable HTTP caching. The worker adds explicit cache control and storage overhead. Compare cold and warm navigation before rollout.

## Asset rules and releases

1. Intercept GET requests only for script and style destinations on the five approved localhost origins. Require a known filename pattern, an eight-character build hash and no query, range or Authorization header. Credential-free fetches bypass redirects.
2. Use Cache Storage first. Cache only successful JavaScript or CSS responses marked immutable. Storage denial or quota failure must leave the network response usable. Archive old hashed files on the server for the rollback window.
3. Ship normal shared UI changes from Platform. Keep the mutable manifest outside Cache Storage. A refreshed standalone tab reads the new manifest and gets the changed URL. A worker program or bootstrap change is a host deployment for every origin that needs it. Ordinary shared layout changes do not require a worker update.
4. For a real deployment, configure HTTPS origins and asset paths for your own domains. Review CSP, worker scope, CORS, release integrity and cache eviction. Never put partner-specific markup or secrets in a public asset. If another application owns the root worker on a domain, integrate the handler into that registration or deploy under a dedicated scope.

## Reproduce and inspect

Run `python verify-cache.py` on freshly started hosts. The test uses a Chromium context with two tabs, then a separate page with service workers blocked. It changes the Hospital / Medical / Records display settings. Restart Medical to reset.

1. Open [Overview](http://localhost:5310). In DevTools Application, confirm the worker controls the tab. Open Records. Inspect the grid section's `data-display-source` attribute. A cold lookup should show `network`.
2. Navigate away and back within one minute. Expect `document`. A second tab on the same origin can report `worker`. Filter Network by `/display`. Only misses require that call. The context, view and server authorization checks remain live.
3. In **Page settings**, toggle Compact rows and save. Observe the second tab reload, acquire a new key and apply the new spacing. Inspect Cache Storage under `harbor-public-v1`. It should contain only hashed JavaScript and CSS.
4. To reset the demo completely, close the tabs and remove the worker registration and its named cache from the five localhost origins. Reload. Stopping Platform alone tests the packaged shell fallback. It does not turn an EHR into an offline application.

Browser references include [Using service workers](https://developer.mozilla.org/en-US/docs/Web/API/Service_Worker_API/Using_Service_Workers), [worker lifetime](https://developer.mozilla.org/en-US/docs/Web/API/ServiceWorkerGlobalScope) and [Cache Storage semantics](https://developer.mozilla.org/en-US/docs/Web/API/Cache).

# Startup performance and failure isolation

## Summary for stakeholders

The first page no longer waits for permission menus from unrelated applications. A hospital user opening Medical Records can work while Billing is unavailable. The new startup also sends much less CSS and avoids two redundant requests. The measured healthy first-load experience still needs tuning, especially the JavaScript dependency used by the first Kendo control.

## Startup before and after

```mermaid
flowchart TD
    A["Before: open Medical"] --> B["Load shell and full theme"]
    B --> C["Request all four menus"]
    C --> D["Wait for all menus or timeout"]
    D --> E["Load Medical view and tools"]
    E --> F["Show records"]
    G["After: open Medical"] --> H["Render local layout and skeleton"]
    H --> I["Load current Platform release"]
    I --> J["Request Medical menu"]
    I --> K["Request other menus independently"]
    J --> L["Load Medical view, context and tools"]
    L --> M["Show records"]
    K --> N["Add available links and streams"]
```

The initial Razor document renders a generated layout snapshot and its small critical style. The current shared shell replaces it once its stylesheet and script are ready. The snapshot comes from the same layout files and is automatically generated, not maintained four times. It can look older briefly when a standalone application has an older snapshot. Deploy a new snapshot if first-paint appearance must match a new release exactly.

```mermaid
sequenceDiagram
    participant B as Browser
    participant M as Medical
    participant I as Billing
    B->>M: Request session and menu
    B->>I: Request session and menu
    M-->>B: Medical permissions
    B->>M: View, context and records
    M-->>B: Authorized Medical response
    Note over B: Medical is usable
    I-->>B: Later reply or timeout
    B->>B: Add Billing links or show reconnect
```

## What changed

| Concern | Implementation |
| --- | --- |
| Initial blank screen | Shared generated layout in the initial Razor response, with critical CSS and a skeleton. |
| Application discovery | Independent promises in [shell.ts](Client/shell.ts). Only the requested app gates a deep link. Each successful discovery populates that app's menu and connects its stream. The dashboard updates independently. The settings editor waits for menu discovery because it lists all configurable pages. |
| Slow or failed app | Five-second session deadline per host, visible Reconnect action, and route-specific retry. The local launcher keeps surviving hosts running if one child exits. No proxy. Navigation cancellation prevents a previous deep link from mounting late. |
| Menu and SSE | [PolicyState.Menu](Services/Policy.cs) resolves enablement, view and version without constructing effective field projections. Full authorized context is resolved when the page is requested. The demo still initializes synthetic policy defaults for each discovered action and scans permitted pages for SSE cursors. |
| Dashboard data | Fetch cards when the home route is active. A deep link fetches the selected collection. A pending request is coalesced; a successful mutation can force a fresh request. |
| Platform release | The Platform entry document already pins its local shell release through its bootstrap hash, so a redundant manifest fetch is skipped there. Standalone hosts still revalidate the central descriptor. |
| CRUD table | The selected shell bundles the trusted generic markup and parses it on first CRUD navigation. The legacy public endpoint is retained, but no page requests it. |
| Display flags | Compact and striped flags ride in the already-authorized context. Worker flag maintenance happens asynchronously. No extra display call or worker wait gates rendering. |
| Kendo CSS | [widgets.scss](Client/widgets.scss) compiles only the four used widget styles and their dependencies through Sass. Workspace CSS loads first; widget CSS waits until the grid is needed. |
| Kendo JS | ES module splitting shares dependencies and loads editor behavior on first Add/Edit. The package's own core dependency and icon registry are still substantial. |
| Warmup | Optional `npm run start:optimized` builds Release, launches each port, then makes synthetic read-only warm-up calls once hosts accept connections. Startup warm-up time is separate from browser navigation. |
| Diagnostics | Runtime displays shell-ready time, last completed navigation mount duration and session durations. Data completion and paint timing are measured separately by the browser benchmark. |

## Measurement protocol

Use the same machine, browser, build configuration and test data. Run against five hosts after the static shell descriptor is reachable. The baseline is PR head `fd8f13a84d1cad6ae66d2d2f8a54fd7a8605c56d`. Its Debug binaries had the prior shell. The optimized Debug run uses the same protocol. Each run creates three new browser contexts, measures one fresh document and one reload per context, and reports medians. Only the first context sees the first MVC requests of a fresh server process; later contexts are browser-cold and server-warm. This small sample is directional and affected by shared execution environment scheduling. It is not a production load test.

Install Playwright with `python -m pip install playwright` and `python -m playwright install chromium`. Run `npm start` in one terminal, then:

```sh
python benchmark.py
```

Set `RUNS=10` for a larger sample. Set `CHROMIUM` if using an installed executable. Use only one benchmark at a time. Restart all processes between alternatives. The benchmark uses consumer-observable DOM milestones:

- Layout: header present from navigation start (not first paint).
- Dashboard: all four counts numeric from navigation start.
- First Records: click to rows plus initialized Kendo filter.
- Repeat Records: leave and return in the same tab, to rows plus filter. An existing snapshot may render before the background refresh; the metric is not a fresh-data latency measurement.
- Reload: all four counts numeric after full document navigation.
- Fault: direct Medical URL to first row, with Billing's session request delayed seven seconds or aborted immediately. The current five-second session timeout applies independently.

The prior presenter PDF records a different single-run observation from the earlier version and should not be mixed with this comparison.

## Results

Raw measurements are in [benchmark-results.json](benchmark-results.json). Times are milliseconds, with three-context medians except the fault cases (one run each). The warmed Release column changes two variables, configuration and server warm-up, so it is not an isolated optimization attribution.

| Milestone | Before Debug | After Debug | After Release + warmup |
| --- | ---: | ---: | ---: |
| Header DOM | 1041 | 1344 | 759 |
| Dashboard, all counts | 1226 | 1717 | 1085 |
| First Records | 1221 | 1645 | 1282 |
| Repeat Records | 169 | 226 | 162 |
| Dashboard reload | 549 | 835 | 543 |
| Medical with Billing delayed | 6326 | 1827 | 1313 |
| Medical with Billing request aborted | 1143 | 1382 | 1266 |

The Debug fault latency decreased by approximately 71% with a delayed unrelated app. A host that refuses the request immediately never incurs the full timeout, so that case has no guaranteed latency gain. We also ran with the Billing process actually stopped. Medical opened and the dashboard showed an unavailable Billing card and three live streams. That run overlapped other tests, so the observed elapsed time is excluded from this comparison.

The healthy Debug timings regressed in the three-sample comparison. A second optimized run executed while regression tests were running showed 1610 ms dashboard and 1678 ms first Records medians. The warmed Release run recovered the dashboard latency to 1085 ms and improved the header milestone, but first Records remains slightly slower than baseline. Treat these results as a reason to profile, not as a blanket claim of faster loading.

### Asset evidence

| Raw minified asset | Before | After |
| --- | ---: | ---: |
| Initial external CSS | 795,320 bytes | 5,908 bytes |
| Deferred widget CSS | Included in initial CSS | 153,061 bytes |
| Entry HTML | Small placeholder | Generated skeleton plus about 6 KB inline CSS |
| Kendo grid JS | 2,367,357 bytes | About 2.35 MB including shared dependency chunks |

The initial external CSS dropped by 99.3%. Actual transferred bytes depend on compression and the browser cache. The JS reduction is modest after splitting because the same shared vendor dependency is used by the dropdown and the editor. An esbuild metafile inspection showed about 1.83 MB of icon registry JavaScript in this version of Kendo UI Core alone. Preserve vendor behavior and licensing. Before migrating to commercial controls, evaluate supported vendor bundling and icon options. Do not remove arbitrary exports from the vendor's internal icon module.

## Failure and regression testing

Run `python verify-resilience.py` with all five hosts running. It holds Billing discovery indefinitely until Medical has rendered, checks the dashboard remains usable, releases Billing and checks navigation. It then blocks Billing requests, opens the affected route, restores the connection and verifies Retry.

To exercise a real missing host:

```sh
# After building. Use a separate terminal for the browser.
DEMO_SKIP_APP=Billing node start.mjs
```

Open `http://localhost:5310/work/medical` and then Overview. Billing should be unavailable while the other apps work. Start Billing separately on 5312 and press Reconnect Billing. On Windows PowerShell, set `$env:DEMO_SKIP_APP = "Billing"` before launching Node and remove it afterward.

Other suites cover all twelve CRUD flows, independent origins, policy changes and field projection, worker asset caching and fallback, and the Platform-only release. Run them separately against fresh synthetic data. A service worker is not required for normal navigation. No policy or patient information is put into Cache Storage. The authorized server still validates all actions and fields.

## Remaining performance work and acceptance gates

- Collect 10–30 samples per release on a dedicated machine with realistic page data. Capture actual first paint, LCP, CLS, long tasks, transfer bytes and server-side timing. Lower targets remain goals, not proven outcomes.
- A deep link must render without waiting for an unrelated application even when that application never responds. A slow or unavailable owning service must show a recoverable error rather than a blank screen.
- The dashboard must show whichever authorized cards have arrived. All-count readiness still depends on the last healthy app.
- Evaluate Kendo icon and component delivery with the real EHR widget inventory. A full commercial widget suite can have different dependency constraints.
- Separate server-side menu summaries and detailed dictionary storage in the production data layer. At scale, use change events and subscriptions rather than scanning every allowed page each second.
- Profile memory and layout shifts using long clinical sessions. Initial layout is reserved, but zero CLS is not established.
- Warm-up is synthetic-demo-only. For production, use safe app-internal warm-up and readiness probes without creating example credentials or touching patient data.
- The updated build changes bootstrap, inline snapshot, worker asset allowlist and stylesheet manifest. Perform one coordinated initial rollout across these demo origins. Compatible subsequent changes to shared shell, controls and layout still need only a Platform release. Older local snapshots remain useful during outages.

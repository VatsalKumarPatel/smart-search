# Smart Search renderer (JavaScript)

A small, framework-free library that turns a Smart Search response (JSON) into the right view:
**table, cards, detail panel, sentences, timeline, summary tiles, and bar/line charts**.
No build step, no dependencies, no `innerHTML`.

```
server: API result --(descriptor / ViewModelComposer)--> SmartSearchResponse JSON
browser: createRenderer(el).render(json) --> table | cards | panel | timeline | chart ...
```

The server decides *what* the data is (fields, types, links, which layouts are possible).
The library decides *how to draw it* and lets the user switch between the allowed layouts.

## Use it in an MVC page

```html
<link rel="stylesheet" href="~/smart-search/renderer/renderer.css" />
<div id="ss-out"></div>
<script type="module">
  import { createRenderer } from '/smart-search/renderer/index.js';

  const renderer = createRenderer(document.getElementById('ss-out'));
  const load = async (params) => {
      const res = await fetch('/smart-search/results.json?' + new URLSearchParams(params), { credentials: 'same-origin' });
      renderer.render(await res.json());
  };

  renderer.on('page',       (e) => load({ queryId, page: e.page }));
  renderer.on('followup',   (e) => load({ q: e.followUp.text }));
  renderer.on('suggestion', (e) => load({ queryId, clientId: e.suggestion.clientId }));
  renderer.on('linkclick',  (e) => navigator.sendBeacon('/smart-search/click', /* click data */));
  load({ q: 'last visits for vatsal' });
</script>
```

(The static path above depends on how your Razor class library serves its `wwwroot`; adjust it to your project.)

## What the server must send

The library reads the existing `SmartSearchResponse` as JSON. Two things are required on the .NET side:

1. **A JSON endpoint** (for example `GET /smart-search/results.json`) that returns the same view model the Razor partial uses.
2. **camelCase names and string enums**:

```csharp
builder.Services.AddControllers().AddJsonOptions(o =>
{
    o.JsonSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
    o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
});
```

Fields it uses: `layout`, `availableLayouts`, `columns`, `items` (`title`, `subtitle`, `initials`, `fields`, `badges`,
`primaryLink`, `secondaryLinks`, `statement`), `sections` (each is a full response with its own `layout`),
`notes`, `message`, `followUps`, `paging`, `totalCount`, `hasMore`, `nameResolution`, `refine` (see below), plus **one new property for charts**:

```jsonc
"chart": { "kind": "Bar",            // Bar | Line (Pie and others need chartRenderer)
           "title": "Billed by month",
           "labels": ["Aug", "Sep"],
           "valueFormat": "currency", // currency | number
           "series": [{ "name": "Billed", "values": [820, 1200] }] }
```

and the new layout names `Timeline`, `Chart`, `Kpi` in `layout` / `availableLayouts`.

### Too many matches: `refine`

When a search is too broad ("transactions for john" matched 12 clients) the server sends no results, only a message and a few
matches to choose from. The library shows them as buttons, in the response or inside a section:

```jsonc
"refine": { "message": "I found 12 matching client records, which is more than the 5 I can look up at once. Please use a more precise search, for example the full name or MRN, and try again.",
            "totalMatches": 12,
            "options": [ { "label": "John Smith", "detail": "MRN 100245",
                           "prompt": "transactions for John Smith, MRN 100245",     // refined question, as text
                           "pick": "c|clientId|1",                                   // opaque token: re-run the stored query for this record
                           "rerunUrl": "/smart-search/results.json?queryId=...&pick=c%7CclientId%7C1" } ] }
```

Clicking an option raises the `refine` event. Handle it like this:

```js
renderer.on('refine', ({ option }) => {
  if (option.pick) load({ queryId, pick: option.pick });     // preferred: same plan, pinned to that record, no LLM call
  else load({ q: option.prompt });                           // fallback: run the refined question as a new search
});
```

`refine` takes precedence over `message` and over any results view.

## Layouts and when each one can render

| Layout | Draws | Needs |
|---|---|---|
| `List` (alias `table`) | Sortable table, secondary links column | at least one item |
| `Cards` | Card per item | at least one item |
| `Panel` | Detail view per item | at least one item |
| `Statements` | One sentence per item with inline links | items with `statement` |
| `Timeline` | Newest first, grouped by the first date field | every item has a `Date`/`DateTime` field |
| `Kpi` | Number tiles (max 8) | every item has a `Number` field |
| `Chart` | Built-in SVG bar or line chart, plus a hidden data table for screen readers | `chart` with labels and series |

The toggle is built from `layout` + `availableLayouts`, keeping only layouts the data can actually render.
If the requested layout cannot render, the library falls back to the next available one, then to the table.

## API

```js
const r = createRenderer(container, {
  origin: location.origin,      // absolute links are allowed only for this origin
  locale: 'en-US', currency: 'USD',
  layoutChange: 'local',        // 'local' = switch with data already loaded; 'server' = only raise "layoutchange"
  views: [ /* custom views */ ],
  chartRenderer: (spec, hostEl, ctx) => cleanupFn,   // optional: Chart.js / ECharts
  labels: { noResults: '...' },                      // translations
});
r.render(response);   r.setLayout(sectionIndex, 'cards');   r.registerView(view);   r.destroy();
r.on('linkclick' | 'layoutchange' | 'page' | 'followup' | 'suggestion' | 'refine' | 'render', handler);   // returns an unsubscribe fn
```

**Custom view**: `{ id, label, canRender(section, ctx) => bool, render(section, ctx) => Node }`.
`ctx.h(tag, props, ...children)` builds elements safely and `ctx.link(link, text, item)` builds a checked anchor.

**Chart.js** (for pie, stacked, etc.):

```js
createRenderer(el, { chartRenderer: (spec, host) => {
  const canvas = document.createElement('canvas'); host.appendChild(canvas);
  const c = new Chart(canvas, { type: spec.kind.toLowerCase(),
      data: { labels: spec.labels, datasets: spec.series.map(s => ({ label: s.name, data: s.values })) } });
  return () => c.destroy();
}});
```

## Safety

- Server text is only ever set with `textContent` / `setAttribute`, so `<script>` or `<img onerror>` in data is shown as text.
- Links must come from the server (`ILinkProvider`, permission-checked). The library still refuses `javascript:`, `data:`,
  protocol-relative and cross-origin URLs and shows the label as plain text instead.
- A view that throws is replaced by an error message for that section only. Other sections still render.
- Responses contain PHI. Send `Cache-Control: no-store` on the JSON endpoint, as the HTML endpoint does today.

## Styling

`renderer.css` uses `ssr-` classes and CSS variables (`--ssr-primary`, `--ssr-surface`, ...). When the existing
`smart-search.css` tokens (`--ss-*`) are loaded, they are used as fallbacks.

## Tests and demo

```
cd tests/SmartSearch.Renderer.Tests && npm install && npm test     # 17 jsdom tests
cd src/SmartSearch.Web/wwwroot/smart-search/renderer && npx serve .  # open /demo.html
```

## Files

```
index.js        createRenderer, view registry, toggle, sections, paging, events
model.js        response helpers (showIn flags, sorting, layout ids)
dom.js          safe element builders, URL check
views/          list, cards, panel, statements, timeline, kpi, chart (+ shared)
renderer.css    styles      demo.html   sample page
```

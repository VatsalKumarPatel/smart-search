import { Application, Service, escapeText as esc } from "./data";
import type { Page, Platform } from "./contracts";

const main = document.querySelector("main")!;
const rail = document.querySelector("#rail")!;
const toggle = document.querySelector("#toggle")!;
toggle.addEventListener("click", () => {
    rail.toggleAttribute("hidden");
    toggle.setAttribute("aria-expanded", String(!rail.hasAttribute("hidden")));
});

const host = document.body.dataset.host;
const unified = host === "Platform";
const apps = [
    new Application("CoreApp", 5311, ["Team", "Departments", "Locations"], ["On duty", "Open", "Active"], sync),
    new Application("Billing", 5312, ["Invoices", "Payments", "Refunds"], ["Pending", "Received", "Requested"], sync),
    new Application("Medical", 5313, ["Records", "Prescriptions", "Tests"], ["In review", "Draft", "Ordered"], sync),
    new Application("Clinical", 5314, ["Visits", "Referrals", "Tasks"], ["Scheduled", "Sent", "Open"], sync)
].filter(app => unified || app.name === host);
const services = apps.flatMap(app => app.pages);
document.querySelector("header span")!.textContent = unified ? "Unified workspace" : host + " · Standalone";
document.querySelector("#modules")!.innerHTML = apps.map(app =>
    `<small>${app.name}</small>${app.pages.map(page =>
        `<a href="${page.route}">${page.label}</a>`).join("")}`).join("");
const loaded = new Set<string>();
let mounted = 0;
let disposed = 0;
let current: Page | undefined;
let navigation: AbortController | undefined;

function sync(message?: string) {
    document.querySelector("#health")!.textContent =
        apps.filter(s => s.online).length + " of " + apps.length + " streams connected";
    if (message) {
        const feed = document.querySelector("#feed")!;
        const item = document.createElement("article");
        item.innerHTML = `<time>${new Date().toLocaleTimeString()}</time>${esc(message)}`;
        feed.prepend(item);
        if (feed.children.length > 8) feed.lastChild!.remove();
    }
    window.dispatchEvent(new Event("sync"));
}

function dashboard() {
    const billing = services.find(s => s.key === "invoices");
    const cards = services.filter(s => !unified || s.primary);
    const amount = billing?.rows.reduce((sum, row) =>
        sum + (row.status === "Paid" ? 0 : Math.round(Number(row.detail) * 100)), 0) ?? 0;
    const recent = cards.flatMap(s => s.rows.map(row => ({s, row})))
        .sort((a, b) => b.row.updated.localeCompare(a.row.updated)).slice(0, 5);
    main.innerHTML = `<small>Operations / Today</small><h1>Workspace overview</h1>
      <div class="cards">${cards.map(s => `<a href="${s.route}" class="panel">
        <strong>${s.label} ›</strong><b>${s.ready ? s.rows.length : "—"}</b>
        <span>${s.online ? s.rows.filter(r => r.status === s.focus).length + " " + s.focus.toLowerCase() : "Reconnecting…"}</span>
      </a>`).join("")}</div>
      <div class="columns">
        <section class="panel">${billing ? `<h2>Invoice balance</h2>
          <b>${billing.ready ? (amount / 100).toLocaleString("en-IN", {style:"currency",currency:"INR"}) : "—"}</b>
          <p>Outstanding across unpaid invoices</p>
          ${["Pending", "Paid", "Overdue"].map((status,i) => {
              const n = billing.rows.filter(r => r.status === status).length;
              return `<div class="line">${status}<strong>${n}</strong></div>
              <progress class="s${i}" max="${billing.rows.length || 1}" value="${n}"></progress>`;
          }).join("")}
        ` : `<h2>Workspace totals</h2>${cards.map(s =>
          `<a class="line recent" href="${s.route}">${s.label}<strong>${s.rows.length}</strong></a>`).join("")}`}
        </section>
        <section class="panel"><h2>Recently updated</h2>
          ${recent.map(({s,row}) => `<a class="line recent" href="${s.route}">
            <strong>${esc(row.name)}</strong><span>${s.label}</span></a>`).join("")}
        </section>
      </div>`;
}

function runtime() {
    main.innerHTML = `<small>Platform / Diagnostics</small><h1>Runtime</h1>
      <div class="panel"><h2>Page lifetime</h2>
        <p>${mounted} mounted · ${disposed} disposed · ${mounted - disposed} active</p>
        <p>${loaded.size} distinct remote module URLs loaded in this document</p>
        <p>Page counters track lifecycle calls. Inspect heap snapshots for retained objects.</p>
      </div><section class="panel"><h2>Direct connections</h2>
      ${apps.map(s => `<a class="line recent" href="${s.route}"><strong>${s.name}</strong>
        ${s.origin} <span>${s.online ? "Live" : "Reconnecting"}</span></a>`).join("")}</section>`;
}

async function remote(service: Service, signal: AbortSignal): Promise<Page> {
    if (unified && !service.primary) void service.refresh();
    const manifest = await fetch(service.origin + "/dist/manifest.json", {signal, cache: "no-cache"});
    if (!manifest.ok) throw Error("Manifest unavailable");
    const {contract, views, module} = await manifest.json();
    const view = views?.[service.key];
    if (contract !== "3" || !/^\/dist\/page-[\w-]+\.js$/.test(module) ||
        view !== "/views/" + service.key) throw Error("Unsupported release");

    const url = service.origin + module;
    const [template, code, { Grid }] = await Promise.all([
        fetch(service.origin + view, {signal}).then(res => {
            if (!res.ok) throw Error("Template unavailable");
            return res.text();
        }),
        import(url), import("./grid")
    ]);
    signal.throwIfAborted();
    loaded.add(url);
    // Only trusted MVC hosts can supply Razor fragments to this document.
    main.innerHTML = template;
    const root = main.querySelector<HTMLElement>("[data-grid]");
    if (!root || root.dataset.page !== service.key) throw Error("Unexpected MVC view");
    const platform: Platform = {
        createGrid: options => new Grid(root, service, options)
    };
    return code.createPage(platform, service.key);
}

async function navigate() {
    navigation?.abort();
    const {signal} = navigation = new AbortController();
    if (current) {
        current.dispose();
        current = undefined;
        disposed++;
    }
    const path = location.pathname;
    document.querySelectorAll("nav a").forEach(a => {
        if (a.getAttribute("href") === path) a.setAttribute("aria-current", "page");
        else a.removeAttribute("aria-current");
    });
    main.innerHTML = '<div class="skeleton" role="status">Loading workspace…</div>';
    const service = services.find(s => s.route === path);
    try {
        let page: Page;
        if (service) page = await remote(service, signal);
        else {
            if (!["/", "/work/runtime"].includes(path)) throw Error("Unknown route");
            const draw = path === "/" ? dashboard : runtime;
            page = {
                mount() { draw(); window.addEventListener("sync", draw, {signal}); },
                dispose() { window.removeEventListener("sync", draw); }
            };
        }
        if (signal.aborted) return page.dispose();
        current = page;
        mounted++;
        page.mount();
        document.title = (main.querySelector("h1")?.textContent ?? "Workspace") + " • Harbor";
        window.scrollTo(0, 0);
        main.focus({preventScroll: true});
    } catch (error) {
        if (signal.aborted) return;
        if (current) { current.dispose(); current = undefined; disposed++; }
        console.error(error);
        main.innerHTML = '<h1>Workspace unavailable</h1><p>Check the application host and release compatibility.</p><button>Retry</button>';
        main.querySelector("button")!.onclick = navigate;
    }
}

document.addEventListener("click", e => {
    const a = (e.target as Element).closest("a");
    if (!a || a.origin !== location.origin || e.button || e.ctrlKey || e.metaKey || e.altKey || e.shiftKey) return;
    e.preventDefault();
    history.pushState(null, "", a.href);
    void navigate();
});
window.addEventListener("popstate", navigate);
window.addEventListener("pagehide", () => apps.forEach(s => s.disconnect()));
window.addEventListener("pageshow", e => { if (e.persisted) apps.forEach(s => s.connect()); });
apps.forEach(s => s.connect());
void navigate();

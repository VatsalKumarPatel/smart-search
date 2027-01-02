import { chooseProfile, profile } from "./profile";
import { SettingsPage } from "./settings";
import { ResourceManager } from "./runtime/ResourceManager";
import { ViewManager } from "./runtime/ViewManager";
import { LifecycleManager } from "./runtime/LifecycleManager";
import { PageLoader } from "./runtime/PageLoader";
import { NavigationManager } from "./runtime/NavigationManager";
import { Application, escapeText as esc } from "./data";
import type { Page } from "./contracts";

import layout from "./layout/layout.html";
import header from "./layout/header.html";
import navbar from "./layout/navbar.html";
import sidebar from "./layout/right-sidebar.html";

export function start() {
    document.body.innerHTML = layout;
    document.querySelector("[data-header]")!.outerHTML = header;
    document.querySelector("[data-navigation]")!.outerHTML = navbar;
    document.querySelector("[data-sidebar]")!.outerHTML = sidebar;

    const main = document.querySelector("main")!;
    const rail = document.querySelector("#rail")!;
    const toggle = document.querySelector("#toggle")!;
    toggle.addEventListener("click", () => {
        rail.toggleAttribute("hidden");
        toggle.setAttribute("aria-expanded", String(!rail.hasAttribute("hidden")));
    });

    const host = document.body.dataset.host;
    const unified = host === "Platform";
    chooseProfile();
    void initialize();

    async function initialize() {
        const apps = ["CoreApp","Billing","Medical","Clinical"]
            .map((name,i) => new Application(name,5311+i,sync))
            .filter(app => unified || app.name === host);
        const results = await Promise.allSettled(apps.map(app => app.discover()));
        const missing = apps.filter((_,i) => results[i].status === "rejected");
        if (missing.length) {
            const warning = document.createElement("div");
            warning.id = "notice";
            warning.textContent = "Unavailable · " + missing.map(a => a.name).join(", ") + " · ";
            const retry = document.createElement("button");
            retry.textContent = "Reconnect";
            retry.onclick = () => location.reload();
            warning.append(retry);
            document.querySelector("#profile")!.after(warning);
        }
        const admin = profile.role === "Administrator";
        if (admin) document.querySelector("nav p")!.insertAdjacentHTML("beforebegin",
            '<a href="/work/settings">Page settings</a>');
        const services = apps.flatMap(app => app.pages);
        document.querySelector("header span")!.textContent = unified ? "Unified workspace" : host + " · Standalone";
        const menu = document.querySelector("#modules")!;
        const drawMenu = (term = "") => {
            menu.innerHTML = apps.map(app => {
                const matches = app.pages.filter(p => p.label.toLowerCase().includes(term));
                if (!matches.length) return "";
                return `<small>${app.name}</small>` + matches.slice(0,25).map(page =>
                    `<a href="${esc(page.href)}">${esc(page.label)}</a>`).join("") +
                    (matches.length > 25 ? `<small>Search ${matches.length} pages</small>` : "");
            }).join("");
        };
        if (apps.some(app => app.pages.length > 25)) {
            const search = document.createElement("input");
            search.type = "search";
            search.placeholder = "Find a page";
            search.oninput = () => drawMenu(search.value.toLowerCase().trim());
            menu.before(search);
        }
        drawMenu();
        const resources = new ResourceManager();
        const loader = new PageLoader(main, resources, new ViewManager());
        const lifecycle = new LifecycleManager();
        void loader.table.ready().then(() => {
            document.body.dataset.crudSource = loader.table.source;
            sync();
        });
        if (unified) {
            const mode = document.createElement("label");
            mode.className = "direct";
            mode.innerHTML = '<input id="direct" type="checkbox"> Open apps directly';
            document.querySelector("header span")!.after(mode);
        }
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
            const billing = services.find(s => s.key === "invoices" && !s.rows.some(r => r.detail == null));
            const cards = services.filter(s => !s.razorOnly && (!unified ? services.indexOf(s) < 4 : s.primary));
            const amount = billing?.rows.reduce((sum, row) =>
                sum + (row.status === "Paid" ? 0 : Math.round(Number(row.detail) * 100)), 0) ?? 0;
            const recent = cards.flatMap(s => s.rows.map(row => ({s, row})))
                .sort((a, b) => b.row.updated.localeCompare(a.row.updated)).slice(0, 5);
            main.innerHTML = `<small>Operations / Today</small><h1>Workspace overview</h1>
              <div class="cards">${cards.map(s => `<a href="${s.href}" class="panel">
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
                  `<a class="line recent" href="${s.href}">${s.label}<strong>${s.rows.length}</strong></a>`).join("")}`}
                </section>
                <section class="panel"><h2>Recently updated</h2>
                  ${recent.map(({s,row}) => `<a class="line recent" href="${s.href}">
                    <strong>${esc(row.name)}</strong><span>${s.label}</span></a>`).join("")}
                </section>
              </div>`;
        }

        function runtime() {
            const {mounted, disposed} = lifecycle;
            const {pages, controls, hits} = resources.diagnostics;
            main.innerHTML = `<small>Platform / Diagnostics</small><h1>Runtime</h1>
              <div class="panel"><h2>Page lifetime</h2>
                <p>${mounted} mounted · ${disposed} disposed · ${mounted - disposed} active</p>
                <p>${pages.length} distinct remote module URLs loaded in this document</p>
                <p>${hits} cached page module requests</p>
                <p>Shell · ${document.body.dataset.shellSource}</p>
                <p>Common JavaScript · <code class="sources">${esc(import.meta.url)}</code></p>
                <p>CRUD template · ${loader.table.source}</p>
                <h2>Loaded JavaScript</h2>
                <div class="sources">${[controls, ...pages].filter(Boolean).map(url =>
                    `<code>${esc(url)}</code>`).join("") || "Open a business page to load its scripts."}</div>
                <p>Page counters track lifecycle calls. Inspect heap snapshots for retained objects.</p>
              </div><section class="panel"><h2>Direct connections</h2>
              ${apps.map(s => `<a class="line recent" href="${s.href}"><strong>${s.name}</strong>
                ${s.origin} <span>${s.online ? "Live" : "Reconnecting"}</span></a>`).join("")}</section>`;
        }

        async function navigate() {
            const signal = lifecycle.begin();
            const path = location.pathname;
            document.querySelectorAll("nav a").forEach(a => {
                if ((a as HTMLAnchorElement).pathname === path) a.setAttribute("aria-current", "page");
                else a.removeAttribute("aria-current");
            });
            main.innerHTML = '<div class="skeleton" role="status">Loading workspace…</div>';
            const service = services.find(s => s.route === path);
            try {
                let page: Page;
                if (service) {
                    if (!service.primary && !service.razorOnly) void service.refresh();
                    page = await loader.load(service, signal);
                }
                else if (admin && path === "/work/settings") page = new SettingsPage(main,apps);
                else {
                    if (!["/", "/work/runtime"].includes(path)) throw Error("Unknown route");
                    const draw = path === "/" ? dashboard : runtime;
                    page = {
                        mount() { draw(); window.addEventListener("sync", draw, {signal}); },
                        dispose() { window.removeEventListener("sync", draw); }
                    };
                }
                if (signal.aborted) return page.dispose();
                lifecycle.mount(page, signal);
                document.title = (main.querySelector("h1")?.textContent ?? "Workspace") + " • Harbor";
                window.scrollTo(0, 0);
                main.focus({preventScroll: true});
            } catch (error) {
                if (signal.aborted) return;
                lifecycle.dispose();
                console.error(error);
                main.innerHTML = '<h1>Workspace unavailable</h1><p>Check the application host and release compatibility.</p><button>Retry</button>';
                main.querySelector("button")!.onclick = navigate;
            }
        }

        window.addEventListener("policychange", () => {
            if (!document.querySelector("[data-dirty]")) return location.reload();
            apps.forEach(a => a.disconnect());
            const notice = document.createElement("div");
            notice.id = "notice";
            notice.textContent = "Access or configuration changed. Reload to review the new rules. ";
            const reload = document.createElement("button");
            reload.textContent = "Reload";
            reload.onclick = () => location.reload();
            notice.append(reload);
            const dialog = document.querySelector("dialog[open]");
            if (dialog) {
                dialog.prepend(notice);
                dialog.querySelectorAll("input,select,[type=submit]").forEach(el => el.setAttribute("disabled",""));
                dialog.addEventListener("close", () => location.reload(), {once:true});
            } else main.prepend(notice);
        }, {once:true});
        window.addEventListener("pagehide", () => apps.forEach(s => s.disconnect()));
        window.addEventListener("pageshow", e => { if (e.persisted) apps.forEach(s => s.connect()); });
        apps.forEach(s => s.connect());
        new NavigationManager(services, navigate).start();
    }
}

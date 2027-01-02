import { profile } from "./profile";
export interface Item {
    id: number;
    name: string;
    detail: string;
    status: string;
    fields: Record<string,string>;
    revision: number;
    updated: string;
}

export function escapeText(value: string) {
    const el = document.createElement("span");
    el.textContent = value;
    return el.innerHTML.replaceAll('"', "&quot;");
}

export class Service {
    readonly origin: string;
    readonly route: string;
    rows: Item[] = [];
    online = false;
    ready = false;
    private cursor = "";
    private announced = "";
    private pending?: AbortController;
    readonly endpoint: string;

    constructor(readonly app: Application, readonly name: string, readonly label: string, readonly focus: string,
                origin: string, readonly primary: boolean, readonly razorOnly: boolean,
                private notify: (message?: string) => void) {
        this.origin = origin;
        this.route = "/work/" + name.toLowerCase() + (primary ? "" : "/" + this.key);
        this.endpoint = origin + "/api/" + this.key;
    }

    get href() {
        const suffix = this.origin === location.origin ? "" : "#" + new URLSearchParams({demo:"1",...profile});
        return this.origin + this.route + suffix;
    }
    get key() { return this.label.toLowerCase(); }

    get subscribed() {
        return !this.razorOnly && (location.pathname === this.route || (location.pathname === "/" && (this.primary || (document.body.dataset.host !== "Platform" && this.app.pages.indexOf(this) < 4))));
    }

    receive(cursor?: string) {
        this.online = !!cursor;
        if (cursor) this.announced = cursor;
        if (this.subscribed && cursor && cursor !== this.cursor) void this.refresh();
    }

    disconnect() {
        this.pending?.abort();
        this.pending = undefined;
        this.online = false;
    }

    async refresh(force = false) {
        if (this.pending && !force) return;
        if (force) this.pending?.abort();
        const request = this.pending = new AbortController();
        const announcedAtStart = this.announced;
        let completed = false;
        try {
            const res = await this.app.request(this.endpoint, {signal: request.signal});
            if (!res.ok) throw Error();
            const snapshot = await res.json();
            if (request.signal.aborted) return;
            const changed = this.cursor !== snapshot.cursor;
            this.rows = snapshot.rows;
            this.cursor = snapshot.cursor;
            this.ready = true;
            completed = true;
            this.notify(changed ? `${this.label} synced · ${this.rows.length} items` : undefined);
        } catch {
            if (!request.signal.aborted) {
                this.rows = [];
                this.ready = false;
                this.notify();
            }
        } finally {
            if (this.pending === request) {
                this.pending = undefined;
                if (completed && this.subscribed && this.announced !== announcedAtStart &&
                    this.announced !== this.cursor) void this.refresh();
            }
        }
    }
}

interface MenuItem {key:string; title:string; focus:string; primary:boolean; razorOnly:boolean; enabled:boolean; version:number}
interface Cursor {version:number; cursor:string}

export class Application {
    private token = "";
    private source?: AbortController;
    pages: Service[] = [];
    menu: MenuItem[] = [];
    online = false;
    readonly origin: string;

    constructor(readonly name: string, port: number, private notify: () => void) {
        this.origin = document.body.dataset.host === name ? location.origin : "http://localhost:" + port;
    }

    get href() { return this.pages[0]?.href ?? this.origin; }

    discoveryMs?: number;
    async discover() {
        const started = performance.now();
        const response = await fetch(this.origin + "/demo/session", {
            method:"POST", headers:{"Content-Type":"application/json"}, body:JSON.stringify(profile),
            signal:AbortSignal.timeout(5000)
        });
        if (!response.ok) throw Error("Session unavailable");
        const result = await response.json();
        this.discoveryMs = Math.round(performance.now()-started);
        this.token = result.token;
        this.menu = result.pages;
        this.pages = this.menu.filter(p => p.enabled).map(p =>
            new Service(this, this.name, p.title, p.focus, this.origin, p.primary, p.razorOnly, this.notify));
    }

    request(url: string, options: RequestInit = {}) {
        if (new URL(url).origin !== this.origin) throw Error("Unexpected service origin");
        const headers = new Headers(options.headers);
        headers.set("Authorization", "Bearer " + this.token);
        return fetch(url,{...options, headers, redirect:"error", cache:"no-store"});
    }

    // Read this demo's single-line SSE frames via fetch so bearer tokens
    // never appear in the stream URL. One stream per host.
    private async stream(signal: AbortSignal) {
        try {
            const response = await this.request(this.origin + "/events", {signal});
            if (response.status === 401) {
                window.dispatchEvent(new Event("policychange"));
                return;
            }
            if (!response.ok || !response.body) throw Error("Stream unavailable");
            const reader = response.body.pipeThrough(new TextDecoderStream()).getReader();
            let buffer = "";
            while (!signal.aborted) {
                const {done,value} = await reader.read();
                if (done || signal.aborted) break;
                buffer += value;
                const frames = buffer.split("\n\n");
                buffer = frames.pop()!;
                for (const frame of frames) {
                    if (!frame.startsWith("data: ")) continue;
                    const cursors: Record<string,Cursor> = JSON.parse(frame.slice(6));
                    const allowed = this.menu.filter(p => p.enabled);
                    if (allowed.length !== Object.keys(cursors).length ||
                        allowed.some(p => cursors[p.key]?.version !== p.version)) {
                        window.dispatchEvent(new Event("policychange"));
                        return;
                    }
                    this.online = true;
                    this.pages.forEach(p => p.receive(cursors[p.key]?.cursor));
                    this.notify();
                }
            }
        } catch {
            if (signal.aborted) return;
        }
        if (!signal.aborted) {
            this.online = false;
            this.pages.forEach(p => p.receive());
            this.notify();
            setTimeout(() => { if (!signal.aborted) void this.stream(signal); }, 3000);
        }
    }

    connect() {
        if (!this.token) return;
        this.source?.abort();
        this.source = new AbortController();
        void this.stream(this.source.signal);
    }

    disconnect() {
        this.source?.abort();
        this.pages.forEach(page => page.disconnect());
    }
}

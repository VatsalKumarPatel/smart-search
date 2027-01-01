export interface Item {
    id: number;
    name: string;
    detail: string;
    status: string;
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
    private pending?: AbortController;
    readonly endpoint: string;

    constructor(readonly name: string, readonly label: string, readonly focus: string,
                origin: string, readonly primary: boolean,
                private notify: (message?: string) => void) {
        this.origin = origin;
        this.route = "/work/" + name.toLowerCase() + (primary ? "" : "/" + this.key);
        this.endpoint = origin + "/api/" + this.key;
    }

    get href() { return this.origin + this.route; }
    get key() { return this.label.toLowerCase(); }

    get subscribed() {
        return this.primary || document.body.dataset.host !== "Platform" || location.pathname === this.route;
    }

    receive(cursor?: string) {
        this.online = !!cursor;
        if (this.subscribed && cursor && cursor !== this.cursor) void this.refresh();
    }

    disconnect() {
        this.pending?.abort();
        this.online = false;
    }

    async refresh() {
        this.pending?.abort();
        const request = this.pending = new AbortController();
        try {
            const res = await fetch(this.endpoint, {signal: request.signal});
            if (!res.ok) throw Error();
            const snapshot = await res.json();
            if (request.signal.aborted) return;
            const changed = this.cursor !== snapshot.cursor;
            this.rows = snapshot.rows;
            this.cursor = snapshot.cursor;
            this.ready = true;
            this.notify(changed ? `${this.label} synced · ${this.rows.length} items` : undefined);
        } catch {
            if (!request.signal.aborted) {
                this.ready = false;
                this.notify();
            }
        }
    }
}

// One connection per application, even when it has several workspaces.
export class Application {
    private source?: EventSource;
    readonly pages: Service[];
    readonly origin: string;

    constructor(readonly name: string, port: number, labels: string[], focus: string[],
                private notify: () => void) {
        this.origin = document.body.dataset.host === name ? location.origin : "http://localhost:" + port;
        this.pages = labels.map((label, i) =>
            new Service(name, label, focus[i], this.origin, i === 0, notify));
    }

    get online() { return this.pages[0].online; }
    get href() { return this.pages[0].href; }

    connect() {
        this.source = new EventSource(this.origin + "/events");
        this.source.onmessage = e => {
            const cursors = JSON.parse(e.data);
            this.pages.forEach(page => page.receive(cursors[page.key]));
            this.notify();
        };
        this.source.onerror = () => {
            this.pages.forEach(page => page.receive());
            this.notify();
        };
        this.pages.filter(page => page.subscribed).forEach(page => void page.refresh());
    }

    disconnect() {
        this.source?.close();
        this.pages.forEach(page => page.disconnect());
    }
}

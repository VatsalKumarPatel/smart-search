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
    private source?: EventSource;

    constructor(readonly name: string, readonly label: string, readonly focus: string,
                port: number, private notify: (message?: string) => void) {
        this.origin = "http://localhost:" + port;
        this.route = "/work/" + name.toLowerCase();
    }

    connect() {
        this.source = new EventSource(this.origin + "/events");
        this.source.onmessage = event => {
            this.online = true;
            if (event.data !== this.cursor) void this.refresh();
            this.notify();
        };
        this.source.onerror = () => {
            this.online = false;
            this.notify();
        };
        void this.refresh();
    }

    disconnect() {
        this.source?.close();
        this.pending?.abort();
        this.online = false;
    }

    async refresh() {
        this.pending?.abort();
        const request = this.pending = new AbortController();
        try {
            const res = await fetch(this.origin + "/api/items", {signal: request.signal});
            if (!res.ok) throw Error();
            const snapshot = await res.json();
            if (request.signal.aborted) return;
            const changed = this.cursor !== snapshot.cursor;
            this.rows = snapshot.rows;
            this.cursor = snapshot.cursor;
            this.ready = true;
            this.notify(changed ? `${this.name} synced · ${this.rows.length} items` : undefined);
        } catch {
            if (!request.signal.aborted) {
                this.ready = false;
                this.notify();
            }
        }
    }
}

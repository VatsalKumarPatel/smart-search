import type { Page } from "../contracts";

export class LifecycleManager {
    private current?: Page;
    private pending?: AbortController;
    mounted = 0;
    disposed = 0;

    begin(): AbortSignal {
        this.pending?.abort();
        this.dispose();
        this.pending = new AbortController();
        return this.pending.signal;
    }

    mount(page: Page, signal: AbortSignal) {
        if (signal.aborted) return page.dispose();
        this.current = page;
        this.mounted++;
        page.mount();
    }

    dispose() {
        const current = this.current;
        if (!current) return;
        this.current = undefined;
        this.disposed++;
        current.dispose();
    }
}

import type { Page, PageContext } from "../contracts";

interface PageModule {
    createPage(root: HTMLElement, context: PageContext, patient: string): Page;
}
type GridModule = typeof import("../grid");

// Injected by esbuild. Every matching deployment carries the exact same file.
declare const GRID_ASSET: string;
declare const WIDGET_CSS: string;

export class ResourceManager {
    private readonly scripts = new Map<string, Promise<PageModule>>();
    private controls?: Promise<GridModule>;
    private controlsUrl = "";
    private hits = 0;

    get diagnostics() {
        return { pages: [...this.scripts.keys()], controls: this.controlsUrl, hits: this.hits };
    }

    loadPage(origin: string, path: string): Promise<PageModule> {
        if (!/^\/dist\/page-[\w-]+\.js$/.test(path)) throw Error("Invalid page asset");
        const url = origin + path;
        const cached = this.scripts.get(url);
        if (cached) {
            this.hits++;
            return cached;
        }
        // Register the in-flight import so simultaneous navigations share it.
        const pending = import(url).then(module => {
            if (typeof module.createPage !== "function") throw Error("Missing page factory");
            return module as PageModule;
        }).catch(error => {
            this.scripts.delete(url);
            throw error;
        });
        this.scripts.set(url, pending);
        return pending;
    }

    loadControls(origin: string, mirror: string, cssMirror?: string): Promise<GridModule> {
        // One jQuery / Kendo runtime per document. During a rolling deploy the
        // shell can use its own pinned asset if the remote has a different build.
        if (!this.controls) {
            this.controlsUrl = (mirror === GRID_ASSET && cssMirror === WIDGET_CSS ? origin : new URL(import.meta.url).origin) + GRID_ASSET;
            const url = new URL(this.controlsUrl);
            const style = document.createElement("link");
            style.rel = "stylesheet";
            style.crossOrigin = "anonymous";
            style.href = url.origin + WIDGET_CSS;
            const styled = new Promise<void>((resolve,reject) => {
                style.onload = () => resolve();
                style.onerror = () => reject(Error("Widget style unavailable"));
                document.head.append(style);
            });
            this.controls = Promise.all([import(this.controlsUrl),styled]).then(([module]) => module).catch(error => {
                style.remove();
                this.controls = undefined;
                this.controlsUrl = "";
                throw error;
            });
        }
        return this.controls;
    }
}

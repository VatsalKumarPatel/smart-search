import type { Page, PageContext } from "../contracts";

interface PageModule {
    createPage(root: HTMLElement, context: PageContext, patient: string): Page;
}
type GridModule = typeof import("../grid");

// Injected by esbuild. Every matching deployment carries the exact same file.
declare const GRID_ASSET: string;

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

    loadControls(origin: string, mirror: string): Promise<GridModule> {
        // One jQuery / Kendo runtime per document. During a rolling deploy the
        // shell can use its own pinned asset if the remote has a different build.
        if (!this.controls) {
            this.controlsUrl = (mirror === GRID_ASSET ? origin : new URL(import.meta.url).origin) + GRID_ASSET;
            this.controls = import(this.controlsUrl).catch(error => {
                this.controls = undefined;
                this.controlsUrl = "";
                throw error;
            });
        }
        return this.controls;
    }
}

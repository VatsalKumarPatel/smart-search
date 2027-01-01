import type { Service } from "../data";
import type { Page } from "../contracts";
import { ResourceManager } from "./ResourceManager";
import { ViewManager } from "./ViewManager";

export class PageLoader {
    constructor(private outlet: HTMLElement, private resources: ResourceManager, private views: ViewManager) {}

    async load(service: Service, signal: AbortSignal): Promise<Page> {
        const {origin, key} = service;
        const manifest = await fetch(origin + "/dist/manifest.json", {signal, cache: "no-cache"});
        if (!manifest.ok) throw Error("Manifest unavailable");
        const release = await manifest.json();
        if (release.contract !== "3") throw Error("Unsupported contract");
        const [view, module, { Grid }] = await Promise.all([
            this.views.load(service, release.views?.[key], signal),
            this.resources.loadPage(origin, release.module),
            this.resources.loadControls(origin, release.controls)
        ]);
        // Imports cannot be cancelled. Only the current navigation may mount.
        signal.throwIfAborted();
        const instance = module.createPage({
            createGrid: options => new Grid(view.root, service, options)
        }, key);
        const outlet = this.outlet;
        return {
            mount() {
                outlet.replaceChildren(view.fragment);
                instance.mount();
            },
            dispose() { instance.dispose(); }
        };
    }
}

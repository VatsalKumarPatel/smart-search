import { CrudTemplate } from "./CrudTemplate";
import type { Service } from "../data";
import type { Page } from "../contracts";
import { ResourceManager } from "./ResourceManager";
import { ViewManager } from "./ViewManager";

export class PageLoader {
    readonly table = new CrudTemplate();

    constructor(private outlet: HTMLElement, private resources: ResourceManager, private views: ViewManager) {}

    async load(service: Service, signal: AbortSignal): Promise<Page> {
        const {origin, key} = service;
        const manifest = await fetch(origin + "/dist/manifest.json", {signal, cache: "no-cache"});
        if (!manifest.ok) throw Error("Manifest unavailable");
        const release = await manifest.json();
        if (!["3", "4", "5"].includes(release.contract)) throw Error("Unsupported contract");
        const [view, module, { Grid }, attach] = await Promise.all([
            this.views.load(service, release.views?.[key], signal),
            this.resources.loadPage(origin, release.module),
            this.resources.loadControls(origin, release.controls),
            this.table.ready()
        ]);
        // Imports cannot be cancelled. Only the current navigation may mount.
        signal.throwIfAborted();
        const instance = module.createPage({
            createGrid: options => {
                attach(view.root, options);
                const add = view.root.querySelector("#new");
                if (add && !add.textContent) add.textContent = "+ Add " + options.single;
                return new Grid(view.root, service, options);
            }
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

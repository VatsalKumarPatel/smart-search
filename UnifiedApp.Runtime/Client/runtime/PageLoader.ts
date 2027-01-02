import { displayFlags } from "./DisplayCache";
import { CrudTemplate } from "./CrudTemplate";
import type { Service } from "../data";
import type { Page, PageContext } from "../contracts";
import { profile } from "../profile";
import { ResourceManager } from "./ResourceManager";
import { ViewManager } from "./ViewManager";

export class PageLoader {
    readonly table = new CrudTemplate();

    constructor(private outlet: HTMLElement, private resources: ResourceManager, private views: ViewManager) {}

    async load(service: Service, signal: AbortSignal): Promise<Page> {
        const {origin, key} = service;
        if (service.razorOnly) {
            const {fragment} = await this.views.load(service,"/views/" + key,signal);
            return { mount: () => this.outlet.replaceChildren(fragment), dispose() {} };
        }
        const [manifest, response, view] = await Promise.all([
            fetch(origin + "/dist/manifest.json", {signal, cache:"no-cache"}),
            service.app.request(service.endpoint + "/context",{signal}),
            this.views.load(service, "/views/" + key, signal)
        ]);
        if (!manifest.ok || !response.ok) throw Error("Page unavailable");
        const release = await manifest.json();
        const context: PageContext = await response.json();
        if (release.contract !== "6" || context.page.key !== key) throw Error("Unsupported contract");
        const path = release.modules[key];
        const [module, {Grid}, attach, flags] = await Promise.all([
            path ? this.resources.loadPage(origin,path) : undefined,
            this.resources.loadControls(origin, release.controls, release.widgetCss),
            this.table.ready(),
            displayFlags(context,signal)
        ]);
        signal.throwIfAborted();
        view.root.classList.toggle("compact",flags.compact);
        view.root.classList.toggle("striped",flags.striped);
        view.root.dataset.displaySource = flags.source;
        attach(view.root,context.page);
        const add = view.root.querySelector("#new")!;
        if (context.access.create) add.textContent = "+ Add " + context.page.single;
        else add.remove();
        const grid = new Grid(view.root, service, context);
        const extension = module?.createPage(view.root,context,profile.patient);
        const outlet = this.outlet;
        return {
            mount() {
                outlet.replaceChildren(view.fragment);
                grid.mount();
                extension?.mount();
            },
            dispose() { extension?.dispose(); grid.dispose(); }
        };
    }
}

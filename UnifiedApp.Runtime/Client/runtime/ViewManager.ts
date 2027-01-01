import type { Service } from "../data";

export class ViewManager {
    async load(service: Service, path: string, signal: AbortSignal) {
        if (path !== "/views/" + service.key) throw Error("Unexpected view path");
        const response = await fetch(service.origin + path, {signal});
        if (!response.ok) throw Error("MVC view unavailable");
        const template = document.createElement("template");
        template.innerHTML = await response.text();
        const root = template.content.querySelector<HTMLElement>("[data-grid]");
        if (!root || root.dataset.page !== service.key || template.content.querySelector("script")) {
            throw Error("Unexpected MVC view");
        }
        return {fragment: template.content, root};
    }
}

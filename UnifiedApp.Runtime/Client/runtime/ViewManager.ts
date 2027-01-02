import type { Service } from "../data";
import frame from "../layout/page.html";

export class ViewManager {
    async load(service: Service, path: string, signal: AbortSignal) {
        if (path !== "/views/" + service.key) throw Error("Unexpected view path");
        const response = await service.app.request(service.origin + path, {signal});
        if (!response.ok) throw Error("MVC view unavailable");
        const template = document.createElement("template");
        template.innerHTML = await response.text();
        const fragment = template.content;
        if (fragment.querySelector("script")) throw Error("Unexpected script in MVC view");

        // Earlier hosts returned the complete wrapper. New hosts provide only
        // their business heading. The central release owns the surrounding UI.
        const legacy = fragment.querySelector<HTMLElement>("[data-grid]");
        if (legacy?.dataset.page === service.key) return {fragment, root: legacy};
        const heading = fragment.querySelector<HTMLElement>("h1[data-page]");
        if (!heading || heading.dataset.page !== service.key) throw Error("Unexpected MVC view");
        if (service.razorOnly) return {fragment,root:heading};
        const layout = document.createElement("template");
        layout.innerHTML = frame;
        const root = layout.content.querySelector<HTMLElement>("[data-grid]")!;
        root.dataset.page = service.key;
        root.setAttribute("aria-label", heading.textContent ?? service.label);
        root.querySelector("[data-heading]")!.replaceWith(heading);
        root.querySelector("[data-caption]")!.replaceWith(fragment);
        return {fragment: layout.content, root};
    }
}

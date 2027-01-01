import type { Service } from "../data";

export class NavigationManager {
    constructor(private services: Service[], private navigate: () => Promise<void>) {}

    start() {
        document.addEventListener("click", event => {
            const link = (event.target as Element).closest("a");
            if (!link || event.defaultPrevented || event.button || event.ctrlKey || event.metaKey ||
                event.altKey || event.shiftKey || link.target || link.hasAttribute("download")) return;

            // Physical links remain useful for copy, new tabs and direct navigation.
            const service = this.services.find(s => s.href === link.href);
            if (service && document.querySelector<HTMLInputElement>("#direct")?.checked) return;
            if (!service && (link.origin !== location.origin || !["/", "/work/runtime"].includes(link.pathname))) return;

            event.preventDefault();
            // History must use the current document origin. No HTTP request is made.
            history.pushState(null, "", service?.route ?? link.pathname);
            void this.navigate();
        });
        window.addEventListener("popstate", this.navigate);
        void this.navigate();
    }
}

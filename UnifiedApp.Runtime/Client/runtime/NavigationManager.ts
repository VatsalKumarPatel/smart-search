import { confirmLeave } from "../profile";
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
            if (!service && (link.origin !== location.origin || !["/", "/work/runtime","/work/settings"].includes(link.pathname))) return;

            event.preventDefault();
            if (!confirmLeave()) return;
            // History must use the current document origin. No HTTP request is made.
            history.pushState(null, "", service?.route ?? link.pathname);
            current = location.href;
            void this.navigate();
        });
        let current = location.href;
        window.addEventListener("popstate", () => {
            if (!confirmLeave()) return history.pushState(null,"",current);
            current = location.href;
            void this.navigate();
        });
        void this.navigate();
    }
}

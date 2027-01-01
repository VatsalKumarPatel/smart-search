import fallback from "../../Platform/Views/Shared/_CrudTable.cshtml";
import type { GridOptions } from "../contracts";

declare const PLATFORM_ORIGIN: string;
const endpoint = PLATFORM_ORIGIN + "/ui/v1/crud-table";

// Keep one validated, unmodified prototype per document. A cancelled page
// navigation must not cancel this shared request for the next page.
export class CrudTemplate {
    source = "Loading";
    private readonly prototype = this.load();

    private async load() {
        if (document.body.dataset.shellSource === "Local fallback") {
            this.source = "Local fallback";
            return this.parse(fallback);
        }
        const timeout = new AbortController();
        const timer = setTimeout(() => timeout.abort(), 2500);
        try {
            const response = await fetch(endpoint, {
                credentials: "omit", cache: "no-store", redirect: "error", signal: timeout.signal
            });
            if (!response.ok || !response.headers.get("content-type")?.startsWith("text/html")) {
                throw Error("Template endpoint unavailable");
            }
            const content = this.parse(await response.text());
            this.source = "Platform";
            return content;
        } catch (error) {
            console.warn("Using bundled CRUD template v1", error);
            this.source = "Local fallback";
            return this.parse(fallback);
        } finally {
            clearTimeout(timer);
        }
    }

    private parse(html: string) {
        const template = document.createElement("template");
        template.innerHTML = html;
        const content = template.content;
        const form = content.querySelector<HTMLTemplateElement>("template[data-editor]")?.content;
        const required = ['[data-crud-version="1"]', ".filters select", 'input[type="search"]',
            "#sort", "#results tbody", "[data-wait]", "#retry", ".pages span", "#prev", "#next",
            '[data-label="name"]', '[data-label="detail"]'];
        const fields = ["form", "#dialogTitle", "[data-fields]", "[name=name]", "[name=detail]",
            "select[name=status]", "[role=alert]", "button[type=button]", "button[type=submit]",
            '[data-label="name"]', '[data-label="detail"]'];
        if (!form || content.querySelector("script") || form.querySelector("script") ||
            required.some(selector => !content.querySelector(selector)) ||
            fields.some(selector => !form.querySelector(selector))) {
            throw Error("Incompatible CRUD template");
        }
        return content;
    }

    async ready() {
        const template = await this.prototype;
        return (root: HTMLElement, options: GridOptions) => this.attach(template, root, options);
    }

    private attach(template: DocumentFragment, root: HTMLElement, options: GridOptions) {
        const slot = root.querySelector<HTMLElement>("[data-crud-slot]");
        // Previously deployed MVC hosts can still return the complete v3 fragment.
        if (!slot && root.querySelector("template[data-editor]")) return;
        if (!slot || root.dataset.page !== options.key) throw Error("Invalid CRUD slot");
        const content = template.cloneNode(true) as DocumentFragment;
        const editor = content.querySelector<HTMLTemplateElement>("template[data-editor]")!.content;
        for (const scope of [content, editor]) {
            for (const key of ["name", "detail"] as const) {
                scope.querySelectorAll('[data-label="' + key + '"]').forEach(node => {
                    node.textContent = options[key];
                });
            }
            const select = scope.querySelector("select")!;
            for (const status of options.statuses) select.add(new Option(status, status));
        }
        content.querySelector("input")!.placeholder = "Search " + options.title.toLowerCase();
        editor.querySelector<HTMLInputElement>("[name=detail]")!.inputMode = options.money ? "decimal" : "text";
        slot.replaceChildren(content);
    }
}

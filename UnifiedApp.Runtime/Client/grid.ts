import { Controls } from "./controls";
import type { PageContext, Page } from "./contracts";
import { escapeText as esc, Service, type Item } from "./data";

export class Grid implements Page {
    private controls?: Controls;
    private editor?: import("./editor").EditorControls;
    private editing = false;
    private life = new AbortController();
    private dialog = document.querySelector("dialog")!;
    private index = 0;
    private order = "updated";

    constructor(private root: HTMLElement, private service: Service, private context: PageContext) {}

    private get options() { return this.context.page; }

    mount() {
        const o = this.options;
        const detail = this.root.querySelector('th[data-label="detail"]')!;
        for (const field of this.context.fields) {
            const column = document.createElement("th");
            column.textContent = field.label;
            detail.parentElement!.insertBefore(column,detail.parentElement!.querySelector("th:nth-last-child(2)"));
        }
        if (this.context.access.detail === "hidden") detail.remove();
        this.controls = new Controls(this.root);
        this.controls.filters(() => { this.index = 0; this.draw(); });
        this.root.oninput = () => { this.index = 0; this.draw(); };
        this.root.onclick = e => {
            const button = (e.target as Element).closest("button");
            if (!button) return;
            const item = this.service.rows.find(r => r.id === Number(button.dataset.id));
            switch (button.id) {
                case "sort":
                    this.order = this.order === "updated" ? "name" : "updated";
                    button.textContent = "Sort by " + (this.order === "updated" ? o.name.toLowerCase() : "latest");
                    this.index = 0;
                    break;
                case "new": return this.edit();
                case "prev": this.index--; break;
                case "next": this.index++; break;
                case "retry": return void this.service.refresh();
                default: if (item) return this.edit(item, button.hasAttribute("data-delete"));
            }
            this.draw();
        };
        window.addEventListener("sync", () => this.draw(), {signal: this.life.signal});
        this.draw();
    }

    private draw() {
        const results = this.root.querySelector("#results")!;
        results.querySelector<HTMLElement>("[data-wait]")!.hidden = this.service.ready;
        const body = results.querySelector("tbody")!;
        const summary = results.querySelector(".pages span")!;
        const prev = results.querySelector<HTMLButtonElement>("#prev")!;
        const next = results.querySelector<HTMLButtonElement>("#next")!;
        if (!this.service.ready) {
            body.replaceChildren();
            summary.textContent = "";
            prev.disabled = next.disabled = true;
            return;
        }
        const o = this.options;
        const query = this.root.querySelector("input")!.value.toLowerCase();
        const status = this.root.querySelector("select")!.value;
        const rows = this.service.rows.filter(r => (!status || status === r.status) &&
            ([r.name,r.detail,...Object.values(r.fields)].join(" ")).toLowerCase().includes(query));
        if (this.order === "name") rows.sort((a, b) => a.name.localeCompare(b.name));
        this.index = Math.min(this.index, Math.max(0, Math.ceil(rows.length / this.context.pageSize) - 1));
        const start = 5 * this.index;
        body.innerHTML = rows.slice(start, start + this.context.pageSize).map(r => `
            <tr><td>${esc(r.name)}</td>${this.context.access.detail !== "hidden" ? `<td>${esc(r.detail)}</td>` : ""}
            ${this.context.fields.map(f => `<td>${esc(r.fields[f.code] ?? "")}</td>`).join("")}
            <td><span class="tag s${o.statuses.indexOf(r.status)}">${esc(r.status)}</span></td>
            <td>${this.context.access.edit ? `<button data-id="${r.id}">Edit</button>` : ""}
            ${this.context.access.delete ? `<button class="danger" data-delete data-id="${r.id}">Delete</button>` : ""}</td></tr>`).join("");
        summary.textContent = rows.length
            ? `${start + 1}–${Math.min(start + this.context.pageSize, rows.length)} of ${rows.length}`
            : "No matching items";
        prev.disabled = !start;
        next.disabled = start + this.context.pageSize >= rows.length;
    }

    private async edit(row?: Item, remove = false) {
        if (this.editing || this.dialog.open) return;
        this.editing = true;
        let Editor: typeof import("./editor").EditorControls | undefined;
        if (!remove) {
            try { Editor = (await import("./editor")).EditorControls; }
            catch { alert("Editor unavailable. Try again."); return; }
            finally { this.editing = false; }
        }
        this.editing = false;
        if (this.life.signal.aborted) return;
        const o = this.options;
        const action = remove ? "Delete" : row ? "Edit" : "Add";
        const dialog = this.dialog;
        const template = this.root.querySelector<HTMLTemplateElement>("[data-editor]")!;
        dialog.replaceChildren(template.content.cloneNode(true));
        const form = dialog.querySelector("form")!;
        const submit = form.querySelector<HTMLButtonElement>('[type="submit"]')!;
        form.querySelector("h2")!.textContent = action + " " + o.single;
        if (remove && row) {
            form.querySelector("[data-fields]")!.textContent = "Delete " + row.name + "? This cannot be undone.";
            submit.textContent = "Delete";
        } else if (row) {
            form.querySelector<HTMLInputElement>("[name=name]")!.value = row.name;
            form.querySelector<HTMLInputElement>("[name=detail]")!.value = row.detail;
            form.querySelector("select")!.value = row.status;
        }
        if (!remove) {
            const detail = form.querySelector<HTMLInputElement>("[name=detail]")!;
            if (this.context.access.detail === "hidden") detail.closest("label")!.remove();
            if (this.context.access.detail === "read") detail.disabled = true;
            const group = form.querySelector("[data-fields]")!;
            for (const f of this.context.fields) {
                const label = document.createElement("label");
                label.textContent = f.label + (f.required ? " *" : "");
                const control = document.createElement(f.kind === "select" ? "select" : "input");
                control.name = f.code;
                control.required = f.required;
                if (control instanceof HTMLSelectElement) {
                    control.add(new Option("Choose…",""));
                    f.choices.forEach(choice => control.add(new Option(choice,choice)));
                } else {
                    control.type = f.kind;
                    control.maxLength = f.maxLength;
                }
                control.value = row?.fields[f.code] ?? "";
                label.append(control);
                group.append(label);
            }
            form.oninput = form.onchange = () => form.dataset.dirty = "yes";
        }
        dialog.oncancel = event => {
            if (form.dataset.dirty && !confirm("Discard unsaved changes?")) event.preventDefault();
        };
        form.querySelector("button")!.onclick = () => {
            if (!form.dataset.dirty || confirm("Discard unsaved changes?")) dialog.close();
        };
        form.onsubmit = async e => {
            e.preventDefault();
            submit.disabled = true;
            const url = this.service.endpoint + (row ? "/" + row.id : "");
            try {
                const data = new FormData(form);
                const res = await this.service.app.request(url + (remove ? "?revision=" + row!.revision + "&version=" + this.context.version : ""), {
                    signal: this.life.signal, method: remove ? "DELETE" : row ? "PUT" : "POST",
                    headers: {"Content-Type": "application/json"},
                    body: remove ? undefined : JSON.stringify({
                        name:data.get("name"),status:data.get("status"),
                        detail:this.context.access.detail === "write" ? data.get("detail") : undefined,
                        fields:Object.fromEntries(this.context.fields.map(f => [f.code,data.get(f.code)])),
                        version:this.context.version, revision: row?.revision ?? 0
                    })
                });
                if (!res.ok) throw Error([409, 404].includes(res.status)
                    ? "This item changed. Close and reopen it." : "Check the fields and try again.");
                delete form.dataset.dirty;
                if (dialog.contains(form)) dialog.close();
                if (!this.life.signal.aborted) await this.service.refresh(true);
            } catch (err) {
                form.querySelector("p[role]")!.textContent = (err as Error).message;
                submit.disabled = false;
            }
        };
        dialog.onclose = () => {
            this.editor?.dispose();
            this.editor = undefined;
            form.remove();
        };
        dialog.showModal();
        if (Editor) {
            this.editor = new Editor(form);
            this.editor.editor(o.money);
        }
    }

    dispose() {
        this.life.abort();
        this.controls?.dispose();
        this.editor?.dispose();
        this.root.onclick = this.root.oninput = null;
        this.dialog.close();
        this.dialog.onclose = this.dialog.oncancel = null;
        this.dialog.replaceChildren();
    }
}

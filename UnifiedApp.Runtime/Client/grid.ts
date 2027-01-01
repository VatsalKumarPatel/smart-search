import { Controls } from "./controls";
import type { GridOptions, Page } from "./contracts";
import { escapeText as esc, Service, type Item } from "./data";

export class Grid implements Page {
    private controls?: Controls;
    private editor?: Controls;
    private life = new AbortController();
    private dialog = document.querySelector("dialog")!;
    private index = 0;
    private order = "updated";

    constructor(private root: HTMLElement, private service: Service, private options: GridOptions) {}

    mount() {
        const o = this.options;
        this.root.innerHTML = `
            <div class="line"><h1>${o.title}</h1><button class="primary" id="new">+ Add ${o.single}</button></div>
            <div class="panel">
              <div class="line filters">
                <input type="search" placeholder="Search ${o.title.toLowerCase()}" aria-label="Search">
                <select aria-label="Filter status"><option value="">All statuses</option>
                  ${o.statuses.map(s => `<option>${s}</option>`).join("")}
                </select>
                <button id="sort">Sort by ${o.name.toLowerCase()}</button>
              </div>
              <div id="results"></div>
            </div>`;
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
        if (!this.service.ready) {
            results.innerHTML = '<p>Waiting for records… <button id="retry">Retry</button></p>';
            return;
        }
        const o = this.options;
        const query = this.root.querySelector("input")!.value.toLowerCase();
        const status = this.root.querySelector("select")!.value;
        const rows = this.service.rows.filter(r => (!status || status === r.status) &&
            (r.name + " " + r.detail).toLowerCase().includes(query));
        if (this.order === "name") rows.sort((a, b) => a.name.localeCompare(b.name));
        this.index = Math.min(this.index, Math.max(0, Math.ceil(rows.length / 5) - 1));
        const start = 5 * this.index;
        results.innerHTML = `<div class="scroll"><table>
          <thead><tr><th>${o.name}</th><th>${o.detail}</th><th>Status</th><th>Actions</th></tr></thead>
          <tbody>${rows.slice(start, start + 5).map(r => `
            <tr><td>${esc(r.name)}</td><td>${esc(r.detail)}</td>
            <td><span class="tag s${o.statuses.indexOf(r.status)}">${esc(r.status)}</span></td>
            <td><button data-id="${r.id}">Edit</button>
            <button class="danger" data-delete data-id="${r.id}">Delete</button></td></tr>`).join("")}
          </tbody></table></div>
          <div class="line pages"><span>${rows.length ? `${start + 1}–${Math.min(start + 5, rows.length)} of ${rows.length}` : "No matching items"}</span>
          <button id="prev" ${!start ? "disabled" : ""}>Previous</button>
          <button id="next" ${start + 5 >= rows.length ? "disabled" : ""}>Next</button></div>`;
    }

    private edit(row?: Item, remove = false) {
        const o = this.options;
        const action = remove ? "Delete" : row ? "Edit" : "Add";
        const dialog = this.dialog;
        dialog.innerHTML = `<form>
            <h2 id="dialogTitle">${action} ${o.single}</h2>
            ${remove ? `<p>Delete ${esc(row!.name)}? This cannot be undone.</p>` : `
            <label>${o.name}<input name="name" maxlength="70" required value="${esc(row?.name ?? "")}"></label>
            <label>${o.detail}<input name="detail" required maxlength="100"
                ${o.money ? 'inputmode="decimal"' : ""}
                value="${esc(row?.detail ?? "")}"></label>
            <label>Status<select name="status">${o.statuses.map(s =>
                `<option ${row?.status === s ? "selected" : ""}>${s}</option>`).join("")}</select></label>`}
            <p role="alert"></p>
            <div class="line"><button type="button">Cancel</button>
            <button type="submit" class="primary">${remove ? "Delete" : "Save"}</button></div></form>`;
        const form = dialog.querySelector("form")!;
        const submit = form.querySelector<HTMLButtonElement>('[type="submit"]')!;
        form.querySelector("button")!.onclick = () => dialog.close();
        form.onsubmit = async e => {
            e.preventDefault();
            submit.disabled = true;
            const url = this.service.endpoint + (row ? "/" + row.id : "");
            try {
                const res = await fetch(url + (remove ? "?revision=" + row!.revision : ""), {
                    signal: this.life.signal, method: remove ? "DELETE" : row ? "PUT" : "POST",
                    headers: {"Content-Type": "application/json"},
                    body: remove ? undefined : JSON.stringify({
                        ...Object.fromEntries(new FormData(form)), revision: row?.revision ?? 0
                    })
                });
                if (!res.ok) throw Error([409, 404].includes(res.status)
                    ? "This item changed. Close and reopen it." : "Check the fields and try again.");
                if (dialog.contains(form)) dialog.close();
                if (!this.life.signal.aborted) await this.service.refresh();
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
        if (!remove) {
            this.editor = new Controls(form);
            this.editor.editor(o.money);
        }
    }

    dispose() {
        this.life.abort();
        this.controls?.dispose();
        this.editor?.dispose();
        this.root.onclick = this.root.oninput = null;
        this.dialog.close();
        this.dialog.onclose = null;
        this.dialog.replaceChildren();
    }
}

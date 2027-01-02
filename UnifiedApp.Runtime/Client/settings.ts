import type { Access, Field, Page } from "./contracts";
import { Application, escapeText as esc } from "./data";
import { confirmLeave, profile } from "./profile";

interface Settings {
    version: number;
    partnerConfigs: {enabled:boolean; allowDelete:boolean; pageSize:number; compact:boolean; striped:boolean};
    securityMatrix: Record<string,Access>;
    name: string;
    detail: string;
    dataDictionary: Field[];
}

const check = (label:string, checked:boolean) =>
    `<label><input type="checkbox" ${checked ? "checked" : ""}>${label}</label>`;
const input = (label:string, value:string) =>
    `<label>${label}<input type="text" maxlength="60" required value="${esc(value)}"></label>`;

export class SettingsPage implements Page {
    private request?: AbortController;
    constructor(private main: HTMLElement, private apps: Application[]) {}

    mount() {
        this.main.innerHTML = `<small>${esc(profile.partner)} / Administration</small><h1>Page settings</h1>
            <label>Application and page<select id="target"></select></label><div id="settings"></div>`;
        const target = this.main.querySelector<HTMLSelectElement>("#target")!;
        const targets = this.apps.flatMap(app => app.menu.map(p => ({app,p})));
        for (const {app,p} of targets) target.add(new Option(app.name + " / " + p.title,p.key));
        let index = 0;
        target.onchange = () => {
            if (!confirmLeave()) { target.selectedIndex = index; return; }
            index = target.selectedIndex;
            const {app,p} = targets[index];
            void this.load(app,p.key);
        };
        if (targets.length) target.dispatchEvent(new Event("change"));
    }

    private async load(app: Application, key: string) {
        this.dispose();
        const signal = (this.request = new AbortController()).signal;
        const root = this.main.querySelector<HTMLElement>("#settings")!;
        const url = app.origin + "/settings/" + key;
        root.textContent = "Loading…";
        try {
            const response = await app.request(url,{signal});
            if (!response.ok) throw Error();
            const s: Settings = await response.json();
            if (signal.aborted) return;
            const config = s.partnerConfigs;
            const actions = ["view","create","edit","delete"] as const;
            root.innerHTML = `<form>
              <section class="panel"><h2>Partner configuration · v${s.version}</h2>
              <div class="rules">${check("Enable page",config.enabled)}${check("Allow deletion",config.allowDelete)}
              ${check("Compact rows",config.compact)}${check("Striped rows",config.striped)}
              <label>Rows per page<input type="number" value="${config.pageSize}" min="1" max="50" required></label></div></section>
              <section class="panel"><h2>Security matrix</h2>
              <p>Administrators manage every page. Creation requires write access to the detail field.</p>
              ${Object.entries(s.securityMatrix).map(([role,a]) => `<div class="rules role"><strong>${esc(role)}</strong>
                  ${actions.map(k => check(k,a[k])).join("")}
                  <label>Detail<select>${["write","read","hidden"].map(mode =>
                      `<option ${mode === a.detail ? "selected" : ""}>${mode}</option>`).join("")}</select></label></div>`).join("")}</section>
              <section class="panel"><h2>Data dictionary</h2>
              <div class="rules">${input("Reference label",s.name)}${input("Detail label",s.detail)}</div>
              ${s.dataDictionary.map(f => `<div class="rules field"><strong>${esc(f.code)}</strong>${input("Label",f.label)}
                ${check("Visible",f.visible)}${check("Required",f.required)}
                <label>Order<input type="number" min="1" max="100" value="${f.order}" required></label>
                <label>Max length<input type="number" min="1" max="100" value="${f.maxLength}" required ${f.kind==="text"?"":"disabled"}></label></div>`).join("")}
              </section><p role="alert"></p><button class="primary">Save settings</button></form>`;
            const form = root.querySelector("form")!;
            form.oninput = () => form.dataset.dirty = "yes";
            form.onsubmit = async event => {
                event.preventDefault();
                const [enabled,allowDelete,compact,striped,pageSize,name,detail] = form.querySelectorAll<HTMLInputElement>("section:first-child input, section:last-of-type > .rules:first-of-type input");
                config.compact = compact.checked;
                config.striped = striped.checked;
                config.enabled = enabled.checked;
                config.allowDelete = allowDelete.checked;
                config.pageSize = pageSize.valueAsNumber;
                s.name = name.value;
                s.detail = detail.value;
                root.querySelectorAll(".role").forEach((row,i) => {
                    const a = Object.values(s.securityMatrix)[i];
                    const boxes = row.querySelectorAll("input");
                    actions.forEach((k,j) => a[k] = boxes[j].checked);
                    a.detail = row.querySelector("select")!.value as Access["detail"];
                });
                root.querySelectorAll(".field").forEach((row,i) => {
                    const [label,visible,required,order,max] = row.querySelectorAll("input");
                    Object.assign(s.dataDictionary[i], {label:label.value,visible:visible.checked,
                        required:required.checked,order:order.valueAsNumber,maxLength:max.valueAsNumber});
                });
                const button = form.querySelector("button")!;
                button.disabled = true;
                try {
                    const result = await app.request(url,{method:"PUT",signal,
                        headers:{"Content-Type":"application/json"},body:JSON.stringify(s)});
                    if (result.ok) {
                        delete form.dataset.dirty;
                        location.reload();
                        return;
                    }
                    form.querySelector("[role=alert]")!.textContent = result.status === 409 ?
                        "Settings changed. Reload before editing." : "Check labels and make every required field visible.";
                } catch { form.querySelector("[role=alert]")!.textContent = "Save failed. Check the service."; }
                button.disabled = false;
            };
        } catch { if (!signal.aborted) root.textContent = "Could not load settings."; }
    }
    dispose() { this.request?.abort(); }
}

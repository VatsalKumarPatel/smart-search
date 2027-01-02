// Cross-origin demo links carry only synthetic picker values, never tokens.
const incoming = new URLSearchParams(location.hash.slice(1));
if (incoming.has("demo")) {
    sessionStorage.setItem("demo-profile", JSON.stringify({
        partner:incoming.get("partner"),role:incoming.get("role"),patient:incoming.get("patient")
    }));
    history.replaceState(null,"",location.pathname);
}

export const profile: {partner:string; role:string; patient:string} =
    JSON.parse(sessionStorage.getItem("demo-profile") ?? "null") ??
    {partner:"Hospital",role:"Administrator",patient:"P001"};

export function chooseProfile() {
    const bar = document.createElement("div");
    bar.id = "profile";
    bar.innerHTML = "<strong>Demo session</strong>";
    const choices = {
        partner:["Hospital","Clinic","Diagnostics"],
        role:["Administrator","Physician","Nurse","Receptionist","Billing","Auditor"],
        patient:["P001","P002"]
    };
    for (const key of Object.keys(choices) as (keyof typeof profile)[]) {
        const label = document.createElement("label");
        label.textContent = key;
        const select = document.createElement("select");
        select.id = key;
        choices[key].forEach(value => select.add(new Option(value,value,false,value === profile[key])));
        select.onchange = () => {
            if (!confirmLeave()) { select.value = profile[key]; return; }
            sessionStorage.setItem("demo-profile",JSON.stringify({...profile,[key]:select.value}));
            location.replace("/");
        };
        label.append(select);
        bar.append(label);
    }
    document.querySelector("header")!.after(bar);
    window.addEventListener("beforeunload", e => {
        if (document.querySelector("[data-dirty]")) e.preventDefault();
    });
}

export function confirmLeave() {
    const dirty = document.querySelector("[data-dirty]");
    if (!dirty) return true;
    if (!confirm("Discard unsaved changes?")) return false;
    dirty.removeAttribute("data-dirty");
    return true;
}

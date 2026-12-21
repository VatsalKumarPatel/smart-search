// Live notifications screen. It does NOT open an EventSource: the shell (Shared.Ui app.js)
// owns the single per-tab connection and re-broadcasts each message as an "app:sse" DOM event.
let onNote = null, onState = null, onSubmit = null, formEl = null, statsTimer = null;

export function mount(root) {
  console.log("[live-feed] mount");
  const rows = root.querySelector("#live-rows");
  const connEl = root.querySelector("#live-conn");
  const countEl = root.querySelector("#live-count");
  formEl = root.querySelector("#publish-form");
  const rt = window.appRealtime || { state: "off", recent: [] };

  function addRow(n, atTop) {
    const tr = document.createElement("tr");
    const badge = n.type === "warn" ? "warn" : "on";
    // textContent everywhere: event text is never parsed as HTML
    [String(n.id), new Date(n.at).toLocaleTimeString(), null, n.title, n.body || ""].forEach((v, i) => {
      const td = document.createElement("td");
      if (i === 2) {
        const b = document.createElement("span");
        b.className = "badge " + badge;
        b.textContent = n.type;
        td.appendChild(b);
      } else {
        td.textContent = v;
      }
      tr.appendChild(td);
    });
    atTop ? rows.prepend(tr) : rows.appendChild(tr);
  }

  rt.recent.forEach((n) => addRow(n, false));   // what arrived before this screen mounted
  connEl.textContent = rt.state;
  document.dispatchEvent(new CustomEvent("app:sse-read"));

  onNote = (e) => { addRow(e.detail, true); document.dispatchEvent(new CustomEvent("app:sse-read")); };
  onState = (e) => { connEl.textContent = e.detail; };
  document.addEventListener("app:sse", onNote);
  document.addEventListener("app:sse-state", onState);

  onSubmit = async (e) => {
    e.preventDefault();
    const data = Object.fromEntries(new FormData(formEl));
    const res = await fetch("/sse/publish", {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify(data),
    });
    if (res.ok) { formEl.querySelector("[name=title]").value = ""; formEl.querySelector("[name=body]").value = ""; }
    else console.error("publish failed", res.status, await res.text());
  };
  formEl.addEventListener("submit", onSubmit);

  async function refreshStats() {
    try {
      const s = await (await fetch("/sse/stats")).json();
      countEl.textContent = s.connections + " (" + s.server + ")";
    } catch { countEl.textContent = "?"; }
  }
  refreshStats();
  statsTimer = setInterval(refreshStats, 5000);
}

export function unmount() {
  console.log("[live-feed] unmount");
  if (onNote) document.removeEventListener("app:sse", onNote);
  if (onState) document.removeEventListener("app:sse-state", onState);
  if (formEl && onSubmit) formEl.removeEventListener("submit", onSubmit);
  clearInterval(statsTimer);
  onNote = onState = onSubmit = formEl = null; statsTimer = null;
}

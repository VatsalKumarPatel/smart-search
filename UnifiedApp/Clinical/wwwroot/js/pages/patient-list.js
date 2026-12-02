// Loaded ONLY when the Patients page is shown, and fetched only once (module cache).
// Exports mount()/unmount() so the shell can wire it up and clean it up.

let searchEl = null, onSearch = null;
let formEl = null, onCreated = null;

export function mount(root) {
  console.log("[patient-list] mount");

  // 1. client-side name filter
  searchEl = root.querySelector("#patient-search");
  const tbody = root.querySelector("#patient-rows");
  if (searchEl && tbody) {
    onSearch = function () {
      const q = searchEl.value.trim().toLowerCase();
      tbody.querySelectorAll("tr").forEach(function (tr) {
        const name = (tr.getAttribute("data-name") || "").toLowerCase();
        tr.style.display = name.indexOf(q) >= 0 ? "" : "none";
      });
    };
    searchEl.addEventListener("input", onSearch);
  }

  // 2. clear the add-form after a successful create
  formEl = root.querySelector("#add-patient");
  if (formEl) {
    onCreated = function (e) { if (e.detail && e.detail.successful) formEl.reset(); };
    formEl.addEventListener("htmx:afterRequest", onCreated);
  }
}

export function unmount() {
  console.log("[patient-list] unmount");
  if (searchEl && onSearch) searchEl.removeEventListener("input", onSearch);
  if (formEl && onCreated) formEl.removeEventListener("htmx:afterRequest", onCreated);
  searchEl = onSearch = formEl = onCreated = null;
}

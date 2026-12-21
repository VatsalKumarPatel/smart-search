// Same shape as Clinical/wwwroot/js/pages/patient-list.js's form-reset handling.
let formEl = null, onCreated = null;

export function mount(root) {
  console.log("[widget-staff] mount");
  formEl = root.querySelector("#add-staff");
  if (formEl) {
    onCreated = function (e) { if (e.detail && e.detail.successful) formEl.reset(); };
    formEl.addEventListener("htmx:afterRequest", onCreated);
  }
}

export function unmount() {
  console.log("[widget-staff] unmount");
  if (formEl && onCreated) formEl.removeEventListener("htmx:afterRequest", onCreated);
  formEl = onCreated = null;
}

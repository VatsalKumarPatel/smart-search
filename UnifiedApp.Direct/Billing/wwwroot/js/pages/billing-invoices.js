// A DIFFERENT per-page module, proving each page loads its own JS independently.
let filterEl = null, onChange = null;

export function mount(root) {
  console.log("[billing-invoices] mount");
  const rows = Array.from(root.querySelectorAll("#invoice-rows tr"));
  const totalEl = root.querySelector("#invoice-total");
  filterEl = root.querySelector("#status-filter");

  function recompute() {
    let sum = 0;
    const want = filterEl ? filterEl.value : "";
    rows.forEach(function (tr) {
      const status = tr.getAttribute("data-status");
      const amount = parseFloat(tr.getAttribute("data-amount")) || 0;
      const show = !want || want === status;
      tr.style.display = show ? "" : "none";
      if (show) sum += amount;
    });
    if (totalEl) totalEl.textContent = sum.toLocaleString("en-IN");
  }

  onChange = recompute;
  if (filterEl) filterEl.addEventListener("change", onChange);
  recompute();
}

export function unmount() {
  console.log("[billing-invoices] unmount");
  if (filterEl && onChange) filterEl.removeEventListener("change", onChange);
  filterEl = null; onChange = null;
}

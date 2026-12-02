// Purely computed on mount — no listeners to remove, so unmount() is a no-op. Kept
// exported anyway so this widget honors the same mount/unmount contract as every other
// widget on the dashboard (consistency over convenience).
export function mount(root) {
  console.log("[widget-occupancy] mount");
  root.querySelectorAll("tbody tr").forEach(function (tr) {
    var total = parseFloat(tr.getAttribute("data-total")) || 0;
    var occupied = parseFloat(tr.getAttribute("data-occupied")) || 0;
    var pct = total > 0 ? Math.round((occupied / total) * 100) : 0;
    var bar = tr.querySelector(".occupancy-bar");
    var fill = bar ? bar.querySelector("span") : null;
    if (fill) fill.style.width = pct + "%";
    if (bar) bar.classList.toggle("high", pct >= 85);
  });
}

export function unmount() {
  console.log("[widget-occupancy] unmount");
}

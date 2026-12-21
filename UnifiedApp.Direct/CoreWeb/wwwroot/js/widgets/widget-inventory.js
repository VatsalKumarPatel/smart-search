// Full CRUD widget whose JS also reacts to htmx swaps within its own scope: every time
// a row is added, saved, or reverted (cancel), we re-scan and re-flag rows below their
// reorder level. Scoped to this widget's own root — never touches other widgets.
let root = null, onSwap = null;

function applyLowStock(row) {
  var qty = parseFloat(row.getAttribute("data-quantity"));
  var reorder = parseFloat(row.getAttribute("data-reorder"));
  if (!isNaN(qty) && !isNaN(reorder)) row.classList.toggle("low-stock", qty < reorder);
}

function refresh(root) {
  root.querySelectorAll("tbody tr[data-quantity]").forEach(applyLowStock);
}

export function mount(container) {
  console.log("[widget-inventory] mount");
  root = container;
  refresh(root);
  onSwap = function () { refresh(root); };
  root.addEventListener("htmx:afterSwap", onSwap);
}

export function unmount() {
  console.log("[widget-inventory] unmount");
  if (root && onSwap) root.removeEventListener("htmx:afterSwap", onSwap);
  root = onSwap = null;
}

// Single delegated listener on the widget root, rather than one per row — works for
// rows present at mount time with no extra wiring, and needs only one teardown.
let root = null, onClick = null;

export function mount(container) {
  console.log("[widget-notices] mount");
  root = container;
  onClick = function (e) {
    var link = e.target.closest(".mark-read");
    if (!link) return;
    var row = link.closest(".notice-row");
    if (row) row.classList.toggle("is-read");
  };
  root.addEventListener("click", onClick);
}

export function unmount() {
  console.log("[widget-notices] unmount");
  if (root && onClick) root.removeEventListener("click", onClick);
  root = onClick = null;
}

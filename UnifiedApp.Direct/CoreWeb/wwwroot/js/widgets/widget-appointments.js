let btn = null, onClick = null, tbody = null, ascending = true;

export function mount(root) {
  console.log("[widget-appointments] mount");
  tbody = root.querySelector("tbody");
  btn = root.querySelector(".sort-time");
  if (btn && tbody) {
    onClick = function () {
      var rows = Array.from(tbody.querySelectorAll("tr"));
      rows.sort(function (a, b) {
        var ta = a.getAttribute("data-time"), tb = b.getAttribute("data-time");
        return ascending ? ta.localeCompare(tb) : tb.localeCompare(ta);
      });
      rows.forEach(function (tr) { tbody.appendChild(tr); });
      ascending = !ascending;
      btn.textContent = "Sort by time " + (ascending ? "↓" : "↑");
    };
    btn.addEventListener("click", onClick);
  }
}

export function unmount() {
  console.log("[widget-appointments] unmount");
  if (btn && onClick) btn.removeEventListener("click", onClick);
  btn = onClick = tbody = null;
}

import { exportTableToCsv } from "./lib/csv-export.js";

let btn = null, onClick = null, table = null;

export function mount(root) {
  console.log("[widget-billing-summary] mount");
  table = root.querySelector("table");

  var rows = root.querySelectorAll("tbody tr");
  var totalEl = root.querySelector("#billing-summary-total");
  var sum = 0;
  rows.forEach(function (tr) { sum += parseFloat(tr.getAttribute("data-amount")) || 0; });
  if (totalEl) totalEl.textContent = sum.toLocaleString("en-IN");

  btn = root.querySelector(".export-btn");
  if (btn && table) {
    onClick = function () { exportTableToCsv(table, "billing-summary.csv"); };
    btn.addEventListener("click", onClick);
  }
}

export function unmount() {
  console.log("[widget-billing-summary] unmount");
  if (btn && onClick) btn.removeEventListener("click", onClick);
  btn = onClick = table = null;
}

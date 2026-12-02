import { exportTableToCsv } from "./lib/csv-export.js";

let btn = null, onClick = null, table = null;

export function mount(root) {
  console.log("[widget-invoices-export] mount");
  table = root.querySelector("table");
  btn = root.querySelector(".export-btn");
  if (btn && table) {
    onClick = function () { exportTableToCsv(table, "outstanding-invoices.csv"); };
    btn.addEventListener("click", onClick);
  }
}

export function unmount() {
  console.log("[widget-invoices-export] unmount");
  if (btn && onClick) btn.removeEventListener("click", onClick);
  btn = onClick = table = null;
}

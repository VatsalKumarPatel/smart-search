// Shared helper, imported by every widget that offers CSV export (Outstanding Invoices,
// Recent Medical Records, Billing Summary). A normal static `import` — fetched once by
// the browser's module cache no matter how many widgets import it or how often the
// dashboard is revisited, same de-duplication the shell relies on for page scripts.
export function exportTableToCsv(table, filename) {
  var rows = Array.from(table.querySelectorAll("tr"));
  var csv = rows
    .map(function (tr) {
      return Array.from(tr.querySelectorAll("th,td"))
        .map(function (cell) {
          var text = (cell.textContent || "").trim().replace(/\s+/g, " ");
          return '"' + text.replace(/"/g, '""') + '"';
        })
        .join(",");
    })
    .join("\r\n");

  var blob = new Blob([csv], { type: "text/csv;charset=utf-8;" });
  var url = URL.createObjectURL(blob);
  var a = document.createElement("a");
  a.href = url;
  a.download = filename;
  document.body.appendChild(a);
  a.click();
  a.remove();
  URL.revokeObjectURL(url);
}

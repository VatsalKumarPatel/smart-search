let select = null, onChange = null, rows = null;

export function mount(root) {
  console.log("[widget-followups] mount");
  select = root.querySelector(".clinician-filter");
  rows = Array.from(root.querySelectorAll("tbody tr"));
  if (select) {
    onChange = function () {
      var want = select.value;
      rows.forEach(function (tr) {
        var show = !want || tr.getAttribute("data-clinician") === want;
        tr.style.display = show ? "" : "none";
      });
    };
    select.addEventListener("change", onChange);
  }
}

export function unmount() {
  console.log("[widget-followups] unmount");
  if (select && onChange) select.removeEventListener("change", onChange);
  select = onChange = rows = null;
}

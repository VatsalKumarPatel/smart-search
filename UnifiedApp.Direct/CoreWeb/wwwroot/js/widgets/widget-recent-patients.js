// Loaded only when the Dashboard is on screen, only once (module cache) no matter how
// many times it's revisited. Exports mount()/unmount() like every other page/widget script.
let input = null, onInput = null, rows = null;

export function mount(root) {
  console.log("[widget-recent-patients] mount");
  input = root.querySelector(".widget-filter");
  rows = Array.from(root.querySelectorAll("tbody tr"));
  if (input) {
    onInput = function () {
      var q = input.value.trim().toLowerCase();
      rows.forEach(function (tr) {
        var name = (tr.getAttribute("data-name") || "").toLowerCase();
        tr.style.display = name.indexOf(q) >= 0 ? "" : "none";
      });
    };
    input.addEventListener("input", onInput);
  }
}

export function unmount() {
  console.log("[widget-recent-patients] unmount");
  if (input && onInput) input.removeEventListener("input", onInput);
  input = onInput = rows = null;
}

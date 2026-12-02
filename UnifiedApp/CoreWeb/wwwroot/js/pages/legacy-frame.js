// Host side of an embedded legacy page. The legacy page posts small messages to its parent
// (Legacy/wwwroot/js/legacy-embed.js), and this module acts on them:
//   { type: "legacy:resize",  height }  -> grow or shrink the iframe so there's no inner scrollbar
//   { type: "legacy:title",   title }   -> show the legacy page's title in the shell heading
//   { type: "shell:navigate", path }    -> a link in the legacy page opens a normal shell screen
// postMessage works same-origin AND cross-origin, so this keeps working if a legacy app is
// ever moved to its own host name (then update the origin check below).
let onMessage = null;

export function mount(root) {
  console.log("[legacy-frame] mount");
  const frame = root.querySelector("iframe.legacy-frame");
  const titleEl = root.querySelector("[data-legacy-title]");

  onMessage = function (e) {
    // Only trust messages from OUR origin AND from THIS iframe.
    if (e.origin !== location.origin || !frame || e.source !== frame.contentWindow) return;
    const msg = e.data || {};

    if (msg.type === "legacy:resize" && typeof msg.height === "number") {
      frame.style.height = Math.max(240, Math.ceil(msg.height)) + "px";
    } else if (msg.type === "legacy:title" && typeof msg.title === "string" && titleEl) {
      titleEl.textContent = msg.title;
    } else if (msg.type === "shell:navigate" && typeof msg.path === "string"
               && msg.path.startsWith("/") && !msg.path.startsWith("//")) {
      htmx.ajax("GET", msg.path, "#main-content");   // normal shell navigation, history included
    }
  };
  window.addEventListener("message", onMessage);
}

export function unmount() {
  console.log("[legacy-frame] unmount");
  if (onMessage) window.removeEventListener("message", onMessage);
  onMessage = null;
}

// Host side of an embedded legacy page. The legacy page posts small messages to its parent
// (Legacy/wwwroot/js/legacy-embed.js), and this module acts on them:
//   { type: "legacy:resize",  height }  -> grow or shrink the iframe so there's no inner scrollbar
//   { type: "legacy:title",   title }   -> show the legacy page's title in the shell heading
//   { type: "shell:navigate", url }     -> a link in the legacy page opens a screen of another app
// The legacy app is on its own subdomain, so every message is checked against its exact origin
// (data-legacy-origin on the section, written by the server from Platform:Apps:legacy).
let onMessage = null;

export function mount(root) {
  console.log("[legacy-frame] mount");
  const frame = root.querySelector("iframe.legacy-frame");
  const titleEl = root.querySelector("[data-legacy-title]");

  const legacyOrigin = root.dataset.legacyOrigin;

  onMessage = function (e) {
    // Only trust messages from the legacy app's origin AND from THIS iframe.
    if (!legacyOrigin || e.origin !== legacyOrigin || !frame || e.source !== frame.contentWindow) return;
    const msg = e.data || {};

    if (msg.type === "legacy:resize" && typeof msg.height === "number") {
      frame.style.height = Math.max(240, Math.ceil(msg.height)) + "px";
    } else if (msg.type === "legacy:title" && typeof msg.title === "string" && titleEl) {
      titleEl.textContent = msg.title;
    } else if (msg.type === "shell:navigate" && typeof msg.url === "string") {
      // Follow only URLs on an origin the platform knows (shell or a configured module app).
      let target;
      try { target = new URL(msg.url); } catch { return; }
      const known = Object.values(window.appOrigins || {}).concat([location.origin]);
      if (known.includes(target.origin)) {
        htmx.ajax("GET", target.href, "#main-content");   // normal shell navigation, history included
      }
    }
  };
  window.addEventListener("message", onMessage);
}

export function unmount() {
  console.log("[legacy-frame] unmount");
  if (onMessage) window.removeEventListener("message", onMessage);
  onMessage = null;
}

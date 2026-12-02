// Tiny integration script for a legacy page shown inside the shell's iframe. Does nothing when
// the page is opened on its own. Messages go ONLY to our own origin (the gateway).
(function () {
  if (window.self === window.top) return;
  document.documentElement.classList.add("embedded");

  function post(msg) { window.parent.postMessage(msg, window.location.origin); }

  function sendSize() {
    if (!document.body) return;
    // body height, not documentElement.scrollHeight: that one never shrinks below the
    // iframe's current height, so the frame could only ever grow.
    post({ type: "legacy:resize", height: document.body.getBoundingClientRect().height + 2 });
  }

  document.addEventListener("DOMContentLoaded", function () {
    post({ type: "legacy:title", title: document.title.replace(/ - Legacy Orders$/, "") });
    sendSize();
    if (window.ResizeObserver) new ResizeObserver(sendSize).observe(document.body);

    // Links marked data-shell-nav open a normal shell screen instead of navigating the iframe.
    document.addEventListener("click", function (e) {
      var a = e.target.closest && e.target.closest("[data-shell-nav]");
      if (!a) return;
      e.preventDefault();
      post({ type: "shell:navigate", path: a.getAttribute("data-shell-nav") });
    });
  });
  window.addEventListener("load", sendSize);
})();

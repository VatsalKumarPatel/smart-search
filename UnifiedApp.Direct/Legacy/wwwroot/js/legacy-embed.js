// Tiny integration script for a legacy page shown inside the shell's iframe. Does nothing when
// the page is opened on its own. The shell is on a DIFFERENT origin now, so messages go ONLY to
// the shell's origin, which the layout passes in as data-shell-origin (never "*").
(function () {
  if (window.self === window.top) return;
  document.documentElement.classList.add("embedded");

  var shellOrigin = document.currentScript && document.currentScript.dataset.shellOrigin;
  if (!shellOrigin) return;   // not told who the shell is: stay silent rather than broadcast

  function post(msg) { window.parent.postMessage(msg, shellOrigin); }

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

    // Links marked data-shell-nav open a shell screen instead of navigating the iframe.
    // The value is an absolute URL of one of the platform's apps; the shell checks it.
    document.addEventListener("click", function (e) {
      var a = e.target.closest && e.target.closest("[data-shell-nav]");
      if (!a) return;
      e.preventDefault();
      post({ type: "shell:navigate", url: a.getAttribute("data-shell-nav") });
    });
  });
  window.addEventListener("load", sendSize);
})();

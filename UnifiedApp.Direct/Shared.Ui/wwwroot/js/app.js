(function () {
  if (typeof htmx === "undefined") return;

  var mainContent = document.getElementById("main-content");

  /* ---------- Part 0: cross-origin setup (no gateway) ---------- */
  // The shell page lives on one origin (app.myapp.com); each module answers from its own
  // (clinical.myapp.com ...). So every htmx call to a module is cross-origin:
  //  - withCredentials: the browser sends the session cookie (Domain=.myapp.com) with it.
  //  - the module must answer with CORS headers for the shell origin (Shared.Ui AddPlatform).
  htmx.config.withCredentials = true;
  htmx.config.selfRequestsOnly = false;

  // Public origin of every module, written into the page by the layout (Platform:Apps).
  var appOrigins = {};
  try {
    appOrigins = JSON.parse(document.querySelector('meta[name="platform-apps"]').content);
  } catch (e) { console.error("platform-apps meta missing or invalid", e); }
  window.appOrigins = appOrigins;

  // Build an absolute URL for "clinical/patients" -> https://clinical.myapp.com/patients.
  // Only configured app names resolve, so this can never point at an arbitrary site.
  function appUrl(go) {
    var slash = go.indexOf("/");
    var name = (slash < 0 ? go : go.slice(0, slash)).toLowerCase();
    var rest = slash < 0 ? "/" : go.slice(slash);
    return appOrigins[name] ? appOrigins[name] + rest : null;
  }
  window.appUrl = appUrl;

  /* ---------- Part 1: frozen URL + Back/Forward (unchanged idea) ---------- */
  history.replaceState({ screen: "/" }, "", location.href);
  var fromPopState = false;

  document.body.addEventListener("htmx:afterSwap", function (evt) {
    if (!evt.detail.target || evt.detail.target.id !== "main-content") return;

    // Keep the query string: some screens need it (e.g. /embed?src=/legacy/orders), and
    // Back/Forward must re-fetch exactly the same screen.
    // responseURL is absolute and may belong to a module origin. Keep it whole: Back/Forward
    // must re-fetch exactly the same module URL.
    var url = new URL(evt.detail.xhr.responseURL);
    var path = url.href;

    if (fromPopState) {
      fromPopState = false;              // Back/Forward: do NOT push a new entry
    } else {
      history.pushState({ screen: path }, "", location.href); // frozen URL
    }
    setActiveMenu(url);
    activatePage(evt.detail.target);     // run this page's JS (both cases)
  });

  window.addEventListener("popstate", function (evt) {
    var screen = (evt.state && evt.state.screen) ? evt.state.screen : "/";
    fromPopState = true;
    htmx.ajax("GET", screen, "#main-content");
    setActiveMenu(new URL(screen, location.origin));
  });

  /* ---------- Part 2: per-page JS with load-once + mount/unmount ---------- */
  // An element declares its own script with:  data-page-script="~/js/pages/xyz.js"   (the tag helper makes it absolute: https://clinical.myapp.com/js/pages/xyz.js)
  // A screen can carry ONE such element (an ordinary page) or MANY (a dashboard built out
  // of independent widgets) — every matching element gets its own module instance. Each
  // module exports mount(root) / unmount(). On every swap we:
  //   - unmount every module from the screen we are leaving (remove its listeners/timers)
  //   - dynamic-import each new module (browser caches it => loaded only once, no matter
  //     how many widgets reference the same file or how often the screen is revisited)
  //   - call mount() on each module's own element once it resolves
  var currentPages = [];   // [{ el, mod }] — one entry per data-page-script element on screen

  function activatePage(container) {
    // 1. clean up every module from the screen/widgets we are leaving
    currentPages.forEach(function (entry) {
      if (entry.mod && typeof entry.mod.unmount === "function") {
        try { entry.mod.unmount(); } catch (e) { console.error(e); }
      }
    });
    currentPages = [];

    // 2. does the new screen ask for any scripts? (zero, one, or many)
    var els = container.querySelectorAll("[data-page-script]");
    els.forEach(function (el) {
      var src = el.getAttribute("data-page-script");
      var entry = { el: el, mod: null };
      currentPages.push(entry);

      // 3. import it (cached after first fetch = automatic de-duplication)
      import(src)
        .then(function (mod) {
          entry.mod = mod;
          if (typeof mod.mount === "function") mod.mount(el);
        })
        .catch(function (e) { console.error("page script failed:", src, e); });
    });
  }

  // `url` is the absolute URL of the screen now showing. Menu links hold absolute module URLs
  // (or shell paths), so compare origin first, then path.
  function setActiveMenu(url) {
    document.querySelectorAll(".app-nav a").forEach(function (a) {
      var t = new URL(a.getAttribute("hx-get"), location.origin);
      var active;
      if (t.origin !== url.origin) active = false;
      else if (t.origin === location.origin) {
        // shell screens: "/" is Home only; the others match by prefix
        active = t.pathname === "/" ? url.pathname === "/" : url.pathname.indexOf(t.pathname) === 0;
      } else {
        // a module's own origin: its root link ("/") owns every screen of that module
        active = t.pathname === "/" || url.pathname.indexOf(t.pathname) === 0;
      }
      a.classList.toggle("active", active);
    });
  }

  /* ---------- Part 3: ONE live (SSE) connection per browser tab ---------- */
  // The shell owns the connection, not the pages: it is opened once and survives every
  // htmx swap. Pages never open their own EventSource. They listen for DOM events instead:
  //   document.addEventListener("app:sse", e => e.detail /* notification */)
  //   document.addEventListener("app:sse-state", e => e.detail /* "live" | "reconnecting" | ... */)
  // window.appRealtime.recent holds the last few notifications for pages that mount later.
  //
  // Why one per tab: over HTTP/1.1 a browser allows only 6 connections per site, shared by
  // ALL tabs, and every open SSE stream holds one. Serve the site over HTTPS / HTTP/2 in
  // production (many streams share one connection), or share one stream across tabs with a
  // SharedWorker.
  var realtime = window.appRealtime = { state: "off", recent: [], unread: 0 };

  (function startRealtime() {
    // A shell page loaded inside an iframe must not open a second stream.
    if (window.top !== window.self || !window.EventSource) return;

    var statusEl = document.getElementById("live-status");
    var countEl = statusEl ? statusEl.querySelector(".count") : null;
    var toastHost = document.getElementById("toast-host");
    var es = null;

    function setState(s) {
      realtime.state = s;
      if (statusEl) { statusEl.dataset.state = s; statusEl.title = "Live updates: " + s; }
      document.dispatchEvent(new CustomEvent("app:sse-state", { detail: s }));
    }

    function setUnread(n) {
      realtime.unread = n;
      if (!countEl) return;
      countEl.textContent = n > 99 ? "99+" : String(n);
      countEl.hidden = n === 0;
    }

    function showToast(n) {
      if (!toastHost) return;
      var t = document.createElement("div");
      t.className = "toast" + (n.type === "warn" ? " warn" : "");
      var strong = document.createElement("strong");
      strong.textContent = n.title;            // textContent, never innerHTML: no XSS from events
      t.appendChild(strong);
      if (n.body) { var p = document.createElement("div"); p.textContent = n.body; t.appendChild(p); }
      toastHost.appendChild(t);
      setTimeout(function () { t.remove(); }, 5000);
    }

    function connect() {
      setState("connecting");
      es = new EventSource("/sse/notifications");
      es.onopen = function () { setState("live"); };
      es.onerror = function () {
        // EventSource reconnects by itself (sending Last-Event-ID, so nothing is missed),
        // except when the server answered with an error. Then retry ourselves, later.
        if (es.readyState === EventSource.CLOSED) {
          setState("offline");
          setTimeout(connect, 15000 + Math.random() * 15000);
        } else {
          setState("reconnecting");
        }
      };
      es.addEventListener("notification", function (e) {
        var n;
        try { n = JSON.parse(e.data); } catch (_) { return; }
        realtime.recent.unshift(n);
        if (realtime.recent.length > 50) realtime.recent.pop();
        setUnread(realtime.unread + 1);
        showToast(n);
        document.dispatchEvent(new CustomEvent("app:sse", { detail: n }));
      });
    }

    // Opening the Live screen marks everything as read.
    document.addEventListener("app:sse-read", function () { setUnread(0); });
    connect();
  })();

  /* ---------- initial page (server-rendered into the shell) ---------- */
  setActiveMenu(new URL(location.href));
  if (mainContent) activatePage(mainContent);

  // Deep link: a module redirects a direct visit to  https://app.myapp.com/?go=clinical/patients
  // (see UseShellOnly). Open that screen inside the shell, then tidy the address bar.
  var go = new URLSearchParams(location.search).get("go");
  if (go) {
    var target = appUrl(go);
    history.replaceState({ screen: "/" }, "", location.pathname);
    if (target) htmx.ajax("GET", target, "#main-content");
  }
})();

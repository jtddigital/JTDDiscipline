// Discipline: the only app JS. Small interop shims, no framework [GEN-01].
(() => {
  let skew = 0, haptics = true, wake = null;
  const pad = n => String(n).padStart(2, '0');
  const clock = s => {
    s = Math.max(0, Math.floor(s));
    const h = Math.floor(s / 3600), m = Math.floor(s / 60) % 60;
    return h ? `${h}:${pad(m)}:${pad(s % 60)}` : `${m}:${pad(s % 60)}`;
  };
  const now = () => Date.now() + skew;
  // Only touch the DOM on change, so the observer below doesn't re-trigger itself.
  const set = (el, text) => { if (el.textContent !== text) el.textContent = text; };

  // Countdowns (data-ends), stopwatches (data-since) and rings tick locally,
  // so the server sends nothing per second over ingress [LOG-03, LOG-04].
  function tick() {
    const t = now();
    document.querySelectorAll('[data-ends]').forEach(el => {
      const left = (+el.dataset.ends - t) / 1000;
      const over = left <= 0;
      set(el, over && el.dataset.overtime !== undefined ? '+' + clock(-left) : clock(Math.ceil(left)));
      const host = el.closest('[data-timer]');
      if (host) host.classList.toggle('over', over);
      if (over && !el.dataset.buzzed) {
        el.dataset.buzzed = '1';
        if (el.dataset.buzz !== undefined) vibrate([180, 90, 180]);
      }
      const ring = host && host.querySelector('circle.bar');
      if (ring && el.dataset.total) {
        const len = +ring.getAttribute('stroke-dasharray');
        ring.setAttribute('stroke-dashoffset', (len * (1 - Math.max(0, left) / +el.dataset.total)).toFixed(1));
      }
    });
    document.querySelectorAll('[data-since]').forEach(el => {
      set(el, clock((t - +el.dataset.since) / 1000));
    });
  }
  setInterval(tick, 250);
  let queued = false;
  new MutationObserver(() => { if (!queued) { queued = true; requestAnimationFrame(() => { queued = false; tick(); }); } }).observe(document.documentElement, { subtree: true, childList: true, attributes: true, attributeFilter: ['data-ends', 'data-since'] });

  function vibrate(p) { if (haptics && navigator.vibrate) try { navigator.vibrate(p); } catch { } }

  async function keepAwake(on) {
    try {
      if (on && !wake && 'wakeLock' in navigator && document.visibilityState === 'visible') {
        wake = await navigator.wakeLock.request('screen');
        wake.addEventListener('release', () => wake = null);
      } else if (!on && wake) { await wake.release(); wake = null; }
    } catch { /* needs HTTPS; harmless over HTTP [LOG-08] */ }
  }
  let wantAwake = false;
  document.addEventListener('visibilitychange', () => { if (wantAwake) keepAwake(true); });

  window.discipline = {
    sync(serverMs) { skew = serverMs - Date.now(); tick(); },
    // Theme applies to <html> so derived colors recompute; no flash on load [TH-01, TH-04].
    theme(style, glow, big, h) {
      const r = document.documentElement;
      r.setAttribute('style', style);
      r.classList.toggle('no-glow', !glow);
      r.classList.toggle('big-numbers', big);
      haptics = h;
    },
    vibrate,
    awake(on) { wantAwake = on; return keepAwake(on); },
    focus(sel) { const el = document.querySelector(sel); if (el) { el.focus(); if (el.select) el.select(); } },
    scrollTo(sel) { const el = document.querySelector(sel); if (el) el.scrollIntoView({ block: 'center', behavior: 'smooth' }); },
    live() { isLive = true; hideFail(); },
    report,
  };

  // Connection diagnostics [NF-02]: problems go to the app's log in Home Assistant, and a page
  // whose live connection never starts says so instead of quietly ignoring every tap.
  const t0 = Date.now();
  let isLive = false, lastError = '', sent = 0;
  function report(kind, detail) {
    if (sent++ > 40) return;
    const page = location.pathname.replace(/^.*\/hassio_ingress\/[^/]+/, '') || '/';
    try {
      fetch('diag/client', {
        method: 'POST', keepalive: true, headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ kind, detail: String(detail ?? '').slice(0, 1500), page, ms: Date.now() - t0, ua: navigator.userAgent }),
      }).catch(() => { });
    } catch { }
  }
  const remember = (kind, detail) => { lastError = String(detail ?? ''); report(kind, detail); };
  window.addEventListener('error', e => remember('error', `${e.message} @ ${e.filename}:${e.lineno}`));
  // Blazor reports failed render batches and circuit errors on the console, not as window errors.
  for (const level of ['error', 'warn']) {
    const original = console[level].bind(console);
    console[level] = (...args) => {
      original(...args);
      try { remember('console-' + level, args.map(a => a?.stack || a?.message || (typeof a === 'object' ? JSON.stringify(a) : String(a))).join(' ')); } catch { }
    };
  }
  window.addEventListener('unhandledrejection', e => remember('rejection', e.reason?.stack || e.reason));

  function showFail(why) {
    const box = document.getElementById('live-fail');
    if (!box || isLive) return;
    document.getElementById('live-fail-detail').textContent = why;
    box.hidden = false;
  }
  function hideFail() { const box = document.getElementById('live-fail'); if (box) box.hidden = true; }

  // Forwards SignalR warnings and errors (failed transports, closed connections) to the app log.
  const signalRLog = {
    log(level, message) {
      if (level >= 3) console.warn('[SignalR] ' + message); // reported by the console hook above
      else if (level >= 2) console.info(message);
    },
  };

  // A script or stylesheet that fails to load fires its error on the element, not the window:
  // catch it on the way down and name the file [NF-02].
  window.addEventListener('error', e => {
    const el = e.target;
    if (el && el !== window && (el.src || el.href)) remember('load-failed', `${el.tagName.toLowerCase()} ${el.src || el.href}`);
  }, true);

  // The iOS Home Assistant app was seen never running blazor.web.js (no error, within 1 ms): a bad cached
  // copy or a blocked load. Fetch it fresh and run it inline before giving up [NF-02].
  async function loadBlazorFresh() {
    const tag = document.getElementById('blazor-script');
    const url = tag ? tag.src : new URL('_framework/blazor.web.js', document.baseURI).href;
    let res;
    try { res = await fetch(url, { cache: 'no-store', credentials: 'same-origin' }); }
    catch (e) { remember('fallback', `fetch ${url} failed: ${e?.message || e}`); return false; }
    const code = await res.text();
    report('fallback', `fetch ${url}: ${res.status} ${res.headers.get('content-type')} ${res.headers.get('content-encoding') || 'identity'} ${code.length} chars`);
    if (!res.ok || code.length < 1000) return false;
    const s = document.createElement('script');
    s.setAttribute('autostart', 'false');
    s.textContent = code;
    document.body.appendChild(s);
    return !!window.Blazor;
  }

  function startBlazor() {
    Blazor.start({ circuit: { configureSignalR: b => b.configureLogging(signalRLog) } })
      .catch(e => { remember('start', e?.stack || e); showFail(String(e?.message || e)); });
  }

  document.addEventListener('DOMContentLoaded', async () => {
    setTimeout(() => {
      if (isLive) return;
      report('timeout', `No live connection after 15 s. Last error: ${lastError || 'none'}`);
      showFail(lastError ? `Last error: ${lastError}` : 'Nothing came back from the app within 15 seconds.');
    }, 15000);
    if (window.Blazor) { startBlazor(); return; }
    remember('start', 'blazor.web.js did not run; fetching it fresh');
    if (await loadBlazorFresh()) { report('fallback', 'recovered: blazor.web.js running from a fresh copy'); startBlazor(); }
    else showFail('The app script did not load.');
  });
})();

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
  };
})();

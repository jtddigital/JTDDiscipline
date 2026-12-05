// Theme: ?accent=ember etc. Must sit on <html> so derived custom properties recompute.
document.documentElement.dataset.accent = new URLSearchParams(location.search).get('accent') || 'volt';
function accent() { return getComputedStyle(document.documentElement).getPropertyValue('--accent').trim(); }

// Tiny helpers for the static mockups: icons, charts, fake QR. Not production code.
const ICONS = {
  home: '<path d="M3 10.5 12 3l9 7.5V20a1 1 0 0 1-1 1h-5v-6h-6v6H4a1 1 0 0 1-1-1z"/>',
  dumbbell: '<path d="M6.5 6.5v11M3.5 9v6M17.5 6.5v11M20.5 9v6M6.5 12h11"/>',
  layers: '<path d="m12 3 9 5-9 5-9-5z"/><path d="m3 13 9 5 9-5"/>',
  build: '<rect x="3" y="3" width="18" height="18" rx="5"/><path d="M12 8v8M8 12h8"/>',
  book: '<path d="M5 5a2 2 0 0 1 2-2h12v15H7a2 2 0 0 0-2 2z"/><path d="M5 20a2 2 0 0 0 2 1h12v-3"/>',
  history: '<path d="M3.5 12a8.5 8.5 0 1 0 2.6-6.1L3.5 8.5"/><path d="M3.5 3.5v5h5"/><path d="M12 7.5V12l3 2"/>',
  settings: '<circle cx="12" cy="12" r="3"/><path d="M19.4 15a1.7 1.7 0 0 0 .3 1.8l.1.1a2 2 0 1 1-2.8 2.8l-.1-.1a1.7 1.7 0 0 0-1.8-.3 1.7 1.7 0 0 0-1 1.5V21a2 2 0 1 1-4 0v-.1a1.7 1.7 0 0 0-1.1-1.5 1.7 1.7 0 0 0-1.8.3l-.1.1a2 2 0 1 1-2.8-2.8l.1-.1a1.7 1.7 0 0 0 .3-1.8 1.7 1.7 0 0 0-1.5-1H3a2 2 0 1 1 0-4h.1a1.7 1.7 0 0 0 1.5-1.1 1.7 1.7 0 0 0-.3-1.8l-.1-.1a2 2 0 1 1 2.8-2.8l.1.1a1.7 1.7 0 0 0 1.8.3H9a1.7 1.7 0 0 0 1-1.5V3a2 2 0 1 1 4 0v.1a1.7 1.7 0 0 0 1 1.5 1.7 1.7 0 0 0 1.8-.3l.1-.1a2 2 0 1 1 2.8 2.8l-.1.1a1.7 1.7 0 0 0-.3 1.8V9a1.7 1.7 0 0 0 1.5 1H21a2 2 0 1 1 0 4h-.1a1.7 1.7 0 0 0-1.5 1z"/>',
  play: '<path d="M7.5 4.8v14.4a.8.8 0 0 0 1.2.7l11.5-7.2a.8.8 0 0 0 0-1.4L8.7 4.1a.8.8 0 0 0-1.2.7z" fill="currentColor" stroke="none"/>',
  check: '<path d="m5 12.5 4.5 4.5L19 7.5"/>',
  plus: '<path d="M12 5v14M5 12h14"/>',
  minus: '<path d="M5 12h14"/>',
  search: '<circle cx="11" cy="11" r="7"/><path d="m20 20-3.5-3.5"/>',
  right: '<path d="m9 6 6 6-6 6"/>',
  down: '<path d="m6 9 6 6 6-6"/>',
  left: '<path d="m15 6-6 6 6 6"/>',
  x: '<path d="M6 6l12 12M18 6 6 18"/>',
  trend: '<path d="m3 17 6-6 4 4 8-8"/><path d="M15 7h6v6"/>',
  flame: '<path d="M12 3c.8 3 5 5.2 5 10.2a5 5 0 0 1-10 0c0-2.6 1.4-4.3 2.6-5.3.2 1.6.9 2.6 1.9 3.1.6-3.2-.4-5.4.5-8z"/>',
  trophy: '<path d="M8 4h8v5a4 4 0 0 1-8 0z"/><path d="M8 6H5.5a3 3 0 0 0 3 4M16 6h2.5a3 3 0 0 1-3 4M12 13v4M8.5 20h7M10 17h4v3h-4z"/>',
  timer: '<circle cx="12" cy="13.5" r="7.5"/><path d="M12 9.5v4l2.5 2M10 2.5h4M18.5 6l1.5-1.5"/>',
  clock: '<circle cx="12" cy="12" r="8.5"/><path d="M12 7.5V12l3 2"/>',
  grip: '<g fill="currentColor" stroke="none"><circle cx="9" cy="6" r="1.4"/><circle cx="15" cy="6" r="1.4"/><circle cx="9" cy="12" r="1.4"/><circle cx="15" cy="12" r="1.4"/><circle cx="9" cy="18" r="1.4"/><circle cx="15" cy="18" r="1.4"/></g>',
  calendar: '<rect x="3.5" y="5" width="17" height="15.5" rx="3"/><path d="M3.5 10h17M8 3v4M16 3v4"/>',
  more: '<g fill="currentColor" stroke="none"><circle cx="5.5" cy="12" r="1.6"/><circle cx="12" cy="12" r="1.6"/><circle cx="18.5" cy="12" r="1.6"/></g>',
  phone: '<rect x="7" y="2.5" width="10" height="19" rx="2.5"/><path d="M11 18h2"/>',
  swap: '<path d="M4 8h14l-3.5-3.5M20 16H6l3.5 3.5"/>',
  edit: '<path d="M4 20h4L19 9a2.8 2.8 0 0 0-4-4L4 16z"/><path d="m13.5 6.5 4 4"/>',
  bolt: '<path d="M13 2.5 4.5 13.5h6.5l-1 8 8.5-11h-6.5z"/>',
  arrow: '<path d="M5 12h14M13 6l6 6-6 6"/>',
  arrowup: '<path d="M12 19V5M6.5 10.5 12 5l5.5 5.5"/>',
  repeat: '<path d="M4 11V9a3 3 0 0 1 3-3h12l-3-3M20 13v2a3 3 0 0 1-3 3H5l3 3"/>',
  bars: '<path d="M5 20V11M12 20V4M19 20v-6"/>',
  note: '<path d="M5 4h10l4 4v12H5z"/><path d="M14 4v5h5M8.5 13h7M8.5 16.5h5"/>',
  target: '<circle cx="12" cy="12" r="8.5"/><circle cx="12" cy="12" r="4.5"/><circle cx="12" cy="12" r=".8" fill="currentColor"/>',
  body: '<circle cx="12" cy="4.5" r="2"/><path d="M5 8.5h14M12 8.5v6M12 14.5l-3.5 7M12 14.5l3.5 7"/>',
  wifi: '<path d="M2 8.5a15 15 0 0 1 20 0M5 12a10 10 0 0 1 14 0M8.5 15.5a5 5 0 0 1 7 0"/><circle cx="12" cy="19" r="1" fill="currentColor"/>',
  sparkle: '<path d="M12 3v4M12 17v4M3 12h4M17 12h4M6 6l2.5 2.5M15.5 15.5 18 18M6 18l2.5-2.5M15.5 8.5 18 6"/>',
  filter: '<path d="M4 6h16M7 12h10M10 18h4"/>',
  save: '<path d="m5 12.5 4.5 4.5L19 7.5"/>',
  cable: '<path d="M4 7h4l2 10 4-14 2 7h4"/>',
};

function icon(name, cls = '') {
  return `<svg class="i ${cls}" viewBox="0 0 24 24">${ICONS[name] || ''}</svg>`;
}

function hydrateIcons() {
  document.querySelectorAll('i[data-i]').forEach(el => {
    el.outerHTML = icon(el.dataset.i, el.className);
  });
}

// Smooth line/area chart into an <svg> element.
function lineChart(svg, series, opts = {}) {
  const W = +svg.getAttribute('width'), H = +svg.getAttribute('height');
  const pad = Object.assign({ l: 0, r: 0, t: 8, b: 8 }, opts.pad || {});
  const all = series.flatMap(s => s.data);
  const min = opts.min ?? Math.min(...all), max = opts.max ?? Math.max(...all);
  const n = Math.max(...series.map(s => s.data.length));
  const x = i => pad.l + (i / (n - 1)) * (W - pad.l - pad.r);
  const y = v => pad.t + (1 - (v - min) / (max - min)) * (H - pad.t - pad.b);
  let out = '';
  if (opts.grid) {
    for (let g = 0; g <= opts.grid; g++) {
      const gy = pad.t + g * (H - pad.t - pad.b) / opts.grid;
      const val = Math.round(max - g * (max - min) / opts.grid);
      out += `<line x1="${pad.l}" x2="${W - pad.r}" y1="${gy}" y2="${gy}" stroke="rgba(255,255,255,.06)"/>`;
      if (opts.yLabels) out += `<text x="${pad.l - 10}" y="${gy + 4}" fill="#7B8292" font-size="11" text-anchor="end" font-family="Inter">${val}</text>`;
    }
  }
  if (opts.xLabels) {
    opts.xLabels.forEach((t, i) => {
      if (!t) return;
      out += `<text x="${x(i)}" y="${H - 2}" fill="#7B8292" font-size="11" text-anchor="middle" font-family="Inter">${t}</text>`;
    });
  }
  series.forEach((s, si) => {
    const pts = s.data.map((v, i) => [x(i), y(v)]);
    let d = `M${pts[0][0]},${pts[0][1]}`;
    for (let i = 1; i < pts.length; i++) {
      const [x0, y0] = pts[i - 1], [x1, y1] = pts[i];
      const cx = (x0 + x1) / 2;
      d += ` C${cx},${y0} ${cx},${y1} ${x1},${y1}`;
    }
    const id = `g${Math.random().toString(36).slice(2)}`;
    if (s.area) {
      out += `<defs><linearGradient id="${id}" x1="0" x2="0" y1="0" y2="1"><stop offset="0" stop-color="${s.color}" stop-opacity=".28"/><stop offset="1" stop-color="${s.color}" stop-opacity="0"/></linearGradient></defs>`;
      out += `<path d="${d} L${pts.at(-1)[0]},${H - pad.b} L${pts[0][0]},${H - pad.b} Z" fill="url(#${id})"/>`;
    }
    out += `<path d="${d}" fill="none" stroke="${s.color}" stroke-width="${s.width || 2.2}" stroke-linecap="round" ${s.dash ? 'stroke-dasharray="4 5"' : ''}/>`;
    if (s.dots) pts.forEach(([px, py]) => out += `<circle cx="${px}" cy="${py}" r="3" fill="#14161B" stroke="${s.color}" stroke-width="2"/>`);
    if (s.endDot !== false) {
      const [ex, ey] = pts.at(-1);
      out += `<circle cx="${ex}" cy="${ey}" r="7" fill="${s.color}" opacity=".2"/><circle cx="${ex}" cy="${ey}" r="3.5" fill="${s.color}"/>`;
    }
  });
  svg.innerHTML = out;
}

// Deterministic pseudo-random.
function rng(seed) { return () => (seed = (seed * 16807) % 2147483647) / 2147483647; }

function fakeQR(el, seed = 7) {
  const r = rng(seed), N = 21; let html = '';
  const finder = (x, y) => {
    for (const [fx, fy] of [[0, 0], [N - 7, 0], [0, N - 7]]) {
      const dx = x - fx, dy = y - fy;
      if (dx >= 0 && dx < 7 && dy >= 0 && dy < 7) {
        const edge = dx === 0 || dy === 0 || dx === 6 || dy === 6;
        const core = dx >= 2 && dx <= 4 && dy >= 2 && dy <= 4;
        return edge || core ? 1 : 0;
      }
    }
    return -1;
  };
  for (let y = 0; y < N; y++) for (let x = 0; x < N; x++) {
    const f = finder(x, y);
    const b = f === -1 ? r() > .52 : f === 1;
    html += `<i class="${b ? 'b' : ''}"></i>`;
  }
  el.innerHTML = html;
}

document.addEventListener('DOMContentLoaded', () => {
  hydrateIcons();
  document.querySelectorAll('.qr').forEach((q, i) => fakeQR(q, 11 + i));
  if (window.draw) window.draw();
});

// Shared desktop sidebar: <aside class="side" data-on="today"></aside>
function sidebar(el) {
  const on = el.dataset.on;
  const items = [
    ['today', 'home', 'Today'],
    ['programs', 'layers', 'Programs'],
    ['builder', 'build', 'Workout builder'],
    ['library', 'book', 'Exercises', '214'],
    ['history', 'history', 'History', '87'],
  ];
  const foot = [['settings', 'settings', 'Settings']];
  el.innerHTML = `
    <div class="logo"><div class="mark">${icon('dumbbell', 'sm')}</div><div class="word">DISCIPLINE</div></div>
    <nav class="nav col gap4">
      ${items.map(([k, ic, t, c]) => `<a class="${k === on ? 'on' : ''}">${icon(ic)}${t}${c ? `<span class="count">${c}</span>` : ''}</a>`).join('')}
    </nav>
    <div class="foot col gap12">
      <nav class="nav">${foot.map(([k, ic, t]) => `<a class="${k === on ? 'on' : ''}">${icon(ic)}${t}</a>`).join('')}</nav>
      <div class="lan">
        <div class="ico-tile acc" style="width:40px;height:40px">${icon('home')}</div>
        <div class="col gap4" style="min-width:0">
          <div style="font-size:12.5px;font-weight:600">Home Assistant app</div>
          <div class="row gap6 muted" style="font-size:11.5px"><span class="dot" style="background:var(--accent)"></span>Running · v1.0</div>
        </div>
      </div>
    </div>`;
}
document.addEventListener('DOMContentLoaded', () => {
  document.querySelectorAll('aside.side[data-on]').forEach(sidebar);
  document.querySelectorAll('.qr').forEach((q, i) => fakeQR(q, 11 + i));
}, { once: true });

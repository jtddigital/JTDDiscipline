// Renders the HA store icon/logo and the favicon from the app's brand mark [HA-11].
const { chromium } = require('playwright');
const path = require('path');
const root = process.argv[2] || path.join(__dirname, '..', '..');
const font = 'file://' + path.join(root, 'src/Discipline.Web/wwwroot/fonts/inter.woff2');
const db = (w) => `<svg viewBox="0 0 24 24" width="${w}" height="${w}" fill="none" stroke="#0B0D10" stroke-width="2.4" stroke-linecap="round" stroke-linejoin="round"><path d="M6.5 6.5v11M3.5 9v6M17.5 6.5v11M20.5 9v6M6.5 12h11"/></svg>`;
const page = (w, h, body) => `<!doctype html><html><head><style>
@font-face { font-family: Inter; src: url(${font}); font-weight: 100 900; }
html,body { margin:0; width:${w}px; height:${h}px; background:transparent; font-family:Inter; }
.mark { background:#C8FF3D; display:grid; place-items:center; }
</style></head><body>${body}</body></html>`;
const items = [
  ['discipline/icon.png', 128, 128, `<div class="mark" style="width:128px;height:128px;border-radius:30px">${db(84)}</div>`],
  ['src/Discipline.Web/wwwroot/favicon.png', 64, 64, `<div class="mark" style="width:64px;height:64px;border-radius:15px">${db(44)}</div>`],
  ['discipline/logo.png', 250, 100, `<div style="width:250px;height:100px;border-radius:20px;background:#0B0D10;display:flex;align-items:center;justify-content:center;gap:12px">
     <div class="mark" style="width:44px;height:44px;border-radius:12px">${db(30)}</div>
     <div style="color:#F2F4F7;font-weight:750;letter-spacing:.14em;font-size:21px">DISCIPLINE</div></div>`],
];
(async () => {
  const b = await chromium.launch();
  for (const [out, w, h, body] of items) {
    const p = await b.newPage({ viewport: { width: w, height: h }, deviceScaleFactor: 1 });
    await p.setContent(page(w, h, body)); await p.evaluate(() => document.fonts.ready);
    await p.screenshot({ path: path.join(root, out), omitBackground: true });
    console.log(out); await p.close();
  }
  await b.close();
})();

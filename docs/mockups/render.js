// Renders every mockup to docs/screenshots/*.png
// Usage: node docs/mockups/render.js [scale] [only-name]
const { chromium } = require('playwright');
const path = require('path');

const scale = Number(process.argv[2] || 2);
const only = process.argv[3];
const dir = __dirname;
const out = path.join(dir, '..', 'screenshots');

const shots = [
  ['desktop-today', 1440, 900],
  ['desktop-programs', 1440, 900],
  ['desktop-builder', 1440, 900],
  ['desktop-history', 1440, 900],
  ['phone-today', 390, 844],
  ['phone-workout', 390, 844],
  ['phone-summary', 390, 844],
  ['phone-library', 390, 844],
  ['overview', 1600, 1000],
];

(async () => {
  const browser = await chromium.launch();
  for (const [name, w, h] of shots) {
    if (only && name !== only) continue;
    const page = await browser.newPage({ viewport: { width: w, height: h }, deviceScaleFactor: scale });
    await page.goto('file://' + path.join(dir, name + '.html'));
    await page.waitForLoadState('networkidle');
    await page.evaluate(() => document.fonts.ready);
    await page.screenshot({ path: path.join(out, name + '.png') });
    console.log('rendered', name);
    await page.close();
  }
  await browser.close();
})();

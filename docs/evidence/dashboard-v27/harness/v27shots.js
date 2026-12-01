// v27 screenshots on a SYNTHETIC page: the die-wise card at 360, 390, 768 and 1366 px, light and dark (dark uses the stand-in tokens
// below), for the largest model and for the models with a die without production (HF FRONT) and without CRAM reported (ABVA RR).
// Usage: node v27shots.js <page.html> <out dir>
const { chromium } = require('playwright');
const DARK = ':root{--color-fg:#e8eaef;--color-fg-muted:#a3a9b6;--color-bg:#15171c;--color-panel:#1e2128;--color-border-line:#2c3039;--cds-chart-grid:#262a32;--cds-chart-axis:#3a3f4a;--color-ok:#4ade80;--color-bad:#f87171;--color-warn:#fbbf24}';
(async () => { const b = await chromium.launch(); const [file, dir] = process.argv.slice(2);
  for (const scheme of ['light', 'dark']) for (const w of [360, 390, 768, 1366]) for (const m of [null, 'HF FRONT', 'ABVA RR']) {
    if (m && w !== 390 && w !== 1366) continue;
    const p = await b.newPage({ viewport: { width: w, height: 900 }, deviceScaleFactor: 2 }); await p.goto('file://' + file);
    if (scheme === 'dark') await p.addStyleTag({ content: DARK }); await p.waitForTimeout(500); await p.click('.rj-tab[data-tab="machines"]'); await p.waitForTimeout(300);
    if (m) { await p.selectOption('#rj-diemodel', m); await p.waitForTimeout(200); }
    await (await p.$('#diewise')).screenshot({ path: `${dir}/die_${(m || 'largest').replace(/\s+/g, '_')}_${w}_${scheme}.png` }); await p.close(); }
  await b.close(); })();

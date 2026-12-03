// v28 screenshots on a SYNTHETIC page: the KPI tiles (the "Above" badges, contrast fix) and the die-wise card, at 390 and 1366 px, light
// and dark (dark uses the same stand-in tokens as harness/v28contrast.js). Usage: node v28shots.js <page.html> <out dir>
const { chromium } = require('playwright');
const DARK = ':root{--color-fg:#e8eaef;--color-fg-muted:#a3a9b6;--color-bg:#15171c;--color-panel:#1e2128;--color-border-line:#2c3039;--cds-chart-grid:#262a32;--cds-chart-axis:#3a3f4a;--color-ok:#4ade80;--color-bad:#f87171;--color-warn:#fbbf24;'
  + '--cds-text-secondary:#a3a9b6;--cds-chart-muted:#5b6170;--cds-chart-status-critical:#f87171;--cds-chart-reference:#8a90a0;--cds-surface-popover:#1e2128;--cds-border:#2c3039}';
(async () => { const b = await chromium.launch(); const [file, dir] = process.argv.slice(2);
  for (const scheme of ['light', 'dark']) for (const w of [390, 1366]) {
    const p = await b.newPage({ viewport: { width: w, height: 900 }, deviceScaleFactor: 2 }); await p.goto('file://' + file);
    if (scheme === 'dark') await p.addStyleTag({ content: DARK }); await p.waitForTimeout(500);
    await (await p.$('#kpis')).screenshot({ path: `${dir}/kpis_${w}_${scheme}.png` });
    await p.click('.rj-tab[data-tab="machines"]'); await p.waitForTimeout(300);
    await (await p.$('#diewise')).screenshot({ path: `${dir}/die_${w}_${scheme}.png` });
    await p.selectOption('#rj-diemodel', 'HF FRONT'); await p.waitForTimeout(200); await (await p.$('#diewise')).screenshot({ path: `${dir}/die_HF_FRONT_${w}_${scheme}.png` }); await p.close(); }
  await b.close(); })();

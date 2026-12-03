// v26 screenshots on SYNTHETIC pages: the "Stock between stages" card at 360, 390, 768 and 1366 px, light and dark (dark uses the
// stand-in tokens below, as the local preview has only light tokens), plus the Data & KPIs tab top at 768 px and the KPI tiles at 390 px.
// Usage: node v26shots.js <page.html> <out dir> <tag> [--tabs]
const { chromium } = require('playwright');
const DARK = ':root{--color-fg:#e8eaef;--color-fg-muted:#a3a9b6;--color-bg:#15171c;--color-panel:#1e2128;--color-border-line:#2c3039;--cds-chart-grid:#262a32;--cds-chart-axis:#3a3f4a;--color-ok:#4ade80;--color-bad:#f87171;--color-warn:#fbbf24}';
(async () => { const b = await chromium.launch(); const [file, dir, tag] = process.argv.slice(2), tabs = process.argv.includes('--tabs');
  for (const scheme of ['light', 'dark']) for (const w of [360, 390, 768, 1366]) {
    const p = await b.newPage({ viewport: { width: w, height: 900 }, deviceScaleFactor: 2 }); await p.goto('file://' + file);
    if (scheme === 'dark') await p.addStyleTag({ content: DARK }); await p.waitForTimeout(500);
    if (tabs && w === 390) await (await p.$('#kpis')).screenshot({ path: `${dir}/${tag}_kpis_${w}_${scheme}.png` });
    await p.click('.rj-tab[data-tab="data"]'); await p.waitForTimeout(400);
    if (tabs && w === 768) await p.screenshot({ path: `${dir}/${tag}_datatab_${w}_${scheme}.png` });
    await p.selectOption('#rj-wipstage', 'Shot blasting OK'); await p.waitForTimeout(200);
    await (await p.$('#wip')).screenshot({ path: `${dir}/${tag}_wip_${w}_${scheme}.png` }); await p.close(); }
  await b.close(); })();

// v24: the "Stock between stages" card, 1366 and 390 px, light and dark (synthetic or local data).
const { chromium } = require('playwright');
const DARK = ':root{--color-fg:#e8eaef;--color-fg-muted:#a3a9b6;--color-bg:#15171c;--color-panel:#1e2128;--color-border-line:#2c3039;--cds-chart-grid:#262a32;--cds-chart-axis:#3a3f4a;--color-ok:#4ade80;--color-bad:#f87171;--color-warn:#fbbf24} html,body{background:#15171c}';
(async () => { const b = await chromium.launch(); const [file, dir, tag] = process.argv.slice(2);
  for (const [w, scheme] of [[1366, 'light'], [390, 'light'], [1366, 'dark'], [390, 'dark']]) { const p = await b.newPage({ viewport: { width: w, height: 900 } }); await p.goto('file://' + file);
    if (scheme === 'dark') await p.addStyleTag({ content: DARK }); await p.waitForTimeout(500); await p.click('.rj-tab[data-tab="data"]'); await p.waitForTimeout(400);
    await (await p.$('#wip')).screenshot({ path: `${dir}/${tag}_wip_${w}_${scheme}.png` }); await p.close(); } await b.close(); })();

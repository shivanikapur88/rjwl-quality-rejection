// v21: screenshots of the new and changed cards, light and dark, desktop and phone (local harness, synthetic or local data).
const { chromium } = require('playwright');
const DARK = ':root{--color-fg:#e8eaef;--color-fg-muted:#a3a9b6;--color-bg:#15171c;--color-panel:#1e2128;--color-border-line:#2c3039;--cds-chart-grid:#262a32;--cds-chart-axis:#3a3f4a;--color-ok:#4ade80;--color-bad:#f87171;--color-warn:#fbbf24} html,body{background:#15171c}';
(async () => {
  const b = await chromium.launch(); const [file, dir, tag] = process.argv.slice(2);
  for (const [w, scheme] of [[1366, 'light'], [390, 'light'], [1366, 'dark'], [390, 'dark']]) {
    const p = await b.newPage({ viewport: { width: w, height: 900 }, deviceScaleFactor: 1 });
    await p.goto('file://' + file);
    if (scheme === 'dark') await p.addStyleTag({ content: DARK });
    await p.waitForTimeout(600);
    for (const [tab, ids] of [['overview', ['calendar', 'trend']], ['defects', ['defect-day', 'leak', 'leak-grid']], ['data', ['cr-days', 'publication']], ['models', ['model-detail']]]) {
      await p.click(`.rj-tab[data-tab="${tab}"]`); await p.waitForTimeout(400);
      if (tab === 'defects') {
        await p.evaluate(() => { const c = document.querySelectorAll('#leak-grid td[data-k]')[3]; if (c) c.click(); });
        await p.evaluate(() => { const bar = document.querySelectorAll('#defect-day svg rect[style*="cursor"]')[12]; if (bar) bar.dispatchEvent(new MouseEvent('click', { bubbles: true })); });
        await p.waitForTimeout(200);
      }
      for (const id of ids) { const el = await p.$('#' + id); if (el) await el.screenshot({ path: `${dir}/${tag}_${id}_${w}_${scheme}.png` }); }
    }
    await p.close();
  }
  await b.close();
})();

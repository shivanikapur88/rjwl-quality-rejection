const { chromium } = require('playwright');
(async () => {
  const b = await chromium.launch(); const out = [];
  for (const f of ['preview.html', 'previewv.html']) {
    const p = await b.newPage({ viewport: { width: 390, height: 900 } }); const errs = [];
    p.on('pageerror', (e) => errs.push(e.message)); p.on('console', (m) => { if (m.type() === 'error') errs.push(m.text()); });
    await p.goto('file://' + __dirname + '/' + f); await p.waitForTimeout(800); const t = p.locator('.rj-tab[data-tab="defects"]'); if (await t.count()) { await t.click(); await p.waitForTimeout(400); }
    for (const m of ['SPL FR LW', 'SPL RR LW']) {
      const btn = p.locator(`button[data-leak="${m}"]`); if (await btn.count()) { await btn.first().evaluate((e) => e.click()); await p.waitForTimeout(300); }
      const mfg = await p.evaluate(() => { const e = document.querySelector('[data-draw="leakMfg"], #leakMfg'); return e ? (e.querySelector('svg') ? 'chart' : e.textContent.trim()) : 'no element'; });
      const note = await p.evaluate(() => { const e = document.querySelector('[data-draw="leakNote"], #leakNote'); return e ? e.textContent.trim().slice(0, 140) : ''; });
      out.push(`${f} ${m}: mfg=${mfg} | ${note}`);
    }
    out.push(`${f} errors: ${errs.length ? errs.join(' / ') : 'none'}`);
  }
  console.log(out.join('\n')); await b.close();
})();

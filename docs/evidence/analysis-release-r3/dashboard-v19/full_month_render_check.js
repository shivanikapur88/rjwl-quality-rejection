const { chromium } = require('playwright');
(async () => { const b = await chromium.launch(); const out = [];
  for (const [w, h] of [[1366, 900], [390, 844]]) for (const scheme of ['light', 'dark']) {
    const p = await b.newPage({ viewport: { width: w, height: h }, colorScheme: scheme }); const errs = [];
    p.on('pageerror', (e) => errs.push(e.message)); p.on('console', (m) => { if (m.type() === 'error') errs.push(m.text()); });
    await p.goto('file://' + __dirname + '/nov3_preview.html'); await p.waitForTimeout(900);
    const tabs = await p.$$eval('.rj-tab', (t) => t.map((x) => x.dataset.tab)); const res = {};
    for (const t of tabs) { await p.click(`.rj-tab[data-tab="${t}"]`); await p.waitForTimeout(300);
      res[t] = await p.evaluate(() => ({ sw: document.documentElement.scrollWidth, fails: document.querySelectorAll('.rj-fail').length, empty: [...document.querySelectorAll('section:not([hidden]) [data-draw]')].filter((e) => e.textContent.trim() === '—' && !e.querySelector('svg')).length })); }
    const meta = await p.evaluate(() => document.querySelector('.rj-meta, .rj-banner')?.textContent?.slice(0, 160));
    if (w === 390 && scheme === 'light') await p.screenshot({ path: __dirname + '/nov3_390.png' });
    out.push({ w, scheme, errs, res, meta }); await p.close(); }
  console.log(JSON.stringify(out, null, 0)); await b.close(); })();

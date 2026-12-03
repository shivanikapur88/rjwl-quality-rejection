const { chromium } = require('playwright');
(async () => { const b = await chromium.launch(); const file = process.argv[2]; const out = [];
  for (const w of [1366, 390]) { const p = await b.newPage({ viewport: { width: w, height: 900 } }); const errs = [];
    p.on('pageerror', (e) => errs.push(e.message)); p.on('console', (m) => { if (m.type() === 'error') errs.push('console: ' + m.text()); });
    await p.goto('file://' + file); await p.waitForTimeout(600);
    for (const tab of ['overview', 'models', 'defects', 'data']) { await p.click(`.rj-tab[data-tab="${tab}"]`); await p.waitForTimeout(400);
      const r = await p.evaluate((tab) => { const sec = document.getElementById(tab); const empty = [...sec.querySelectorAll('[data-draw]')].filter((e) => !e.closest('[hidden]') && !e.textContent.trim() && !e.querySelector('svg,table,tr,div,li,option')).map((e) => e.dataset.draw);
        return { tab, sw: document.documentElement.scrollWidth, empty }; }, tab); out.push({ w, ...r }); }
    out.push({ w, errs }); await p.close(); }
  console.log(JSON.stringify(out, null, 0)); await b.close(); })();

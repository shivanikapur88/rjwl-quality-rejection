const { chromium } = require('playwright');
(async () => {
  const b = await chromium.launch(); const p = await b.newPage({ viewport: { width: 390, height: 844 }, deviceScaleFactor: 2 }); const errs = [];
  p.on('pageerror', e => errs.push(e.message)); p.on('console', m => { if (m.type() === 'error') errs.push(m.text()); });
  await p.goto('file://' + __dirname + '/preview.html'); await p.waitForTimeout(900);
  const r = await p.evaluate(() => { const n = document.querySelector('.rj-kpi-foot'); const cs = getComputedStyle(n); return { clamp: cs.webkitLineClamp, h: n.getBoundingClientRect().height }; });
  await p.evaluate(() => document.querySelector('.rj-kpi-foot').click());
  const r2 = await p.evaluate(() => { const n = document.querySelector('.rj-kpi-foot'); return { open: n.classList.contains('rj-open'), h: n.getBoundingClientRect().height }; });
  await p.evaluate(() => document.querySelector('.rj-kpi-foot').click());
  await p.screenshot({ path: __dirname + '/v18_390.png', fullPage: false });
  const sw = await p.evaluate(() => document.documentElement.scrollWidth);
  console.log(JSON.stringify({ r, r2, sw, errs })); await b.close();
})();

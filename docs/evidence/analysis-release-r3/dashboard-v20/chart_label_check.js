const { chromium } = require('playwright');
(async () => { const b = await chromium.launch(); const r = [];
  for (const [w, dsf] of [[1366, 1], [390, 2]]) for (const scheme of ['light', 'dark']) {
    const p = await b.newPage({ viewport: { width: w, height: 900 }, deviceScaleFactor: dsf, colorScheme: scheme }); const errs = [];
    p.on('pageerror', (e) => errs.push(e.message)); await p.goto('file://' + __dirname + '/nov3_preview.html'); await p.waitForTimeout(900);
    const card = await p.$('#trend'); await card.screenshot({ path: `${__dirname}/trend_${w}_${scheme}.png` });
    // overlapping annotation labels inside any chart?
    const clash = await p.evaluate(() => { const out = []; for (const svg of document.querySelectorAll('#trend svg')) { const t = [...svg.querySelectorAll('text.rj-anno')].map((e) => e.getBoundingClientRect());
      for (let i = 0; i < t.length; i++) for (let j = i + 1; j < t.length; j++) { const a = t[i], c = t[j]; if (a.left < c.right && c.left < a.right && a.top < c.bottom && c.top < a.bottom) out.push(i + '/' + j); } } return out; });
    r.push({ w, scheme, errs, clash, sw: await p.evaluate(() => document.documentElement.scrollWidth) }); await p.close(); }
  console.log(JSON.stringify(r)); await b.close(); })();
